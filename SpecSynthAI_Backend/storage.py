import os
import re
import json
import math
import hashlib
import sqlite3
from typing import Any, Optional

import chromadb
from chromadb.api.types import Documents, EmbeddingFunction, Embeddings
import requests


DB_DEFAULT_PATH = "specsynth.db"
CHROMA_DEFAULT_PATH = "./chroma_db"
CHROMA_COLLECTION_NAME = "specsynth_chunks"

# Exact 27 columns from the team's wall catalog Excel/CSV for lossless round-trip export
EXCEL_ROUNDTRIP_COLUMNS = [
    "id",
    "manufacturer",
    "category",
    "series",
    "name_en",
    "name_ja",
    "wall_type",
    "total_thickness_mm",
    "weight_kg_m2_approx",
    "face_layers",
    "insulation",
    "adhesive",
    "joint",
    "stud",
    "runner",
    "stud_spacing_mm",
    "stud_arrangement",
    "fire_resistance",
    "fire_certification",
    "sound_insulation_TLD",
    "sound_certification",
    "u_value_W_m2K",
    "u_value_source",
    "use_cases",
    "catalog_page",
    "catalog_id",
    "source_url",
]


def parse_numeric_nrc(acoustic_rating: Optional[str]) -> Optional[float]:
    """
    Extracts a numeric NRC/SAA value (0.0 to 1.25) from an acoustic rating string.
    """
    if not acoustic_rating:
        return None
    text = str(acoustic_rating)
    nrc_match = re.search(
        r"(?:NRC|SAA)\s*[:=-]?\s*(\d+\.\d+|\.\d+)|(\d+\.\d+|\.\d+)\s*(?:NRC|SAA)",
        text,
        re.IGNORECASE,
    )
    if nrc_match:
        val_str = nrc_match.group(1) or nrc_match.group(2)
        try:
            return float(val_str)
        except ValueError:
            pass

    decimal_matches = re.findall(r"\b(0\.\d+|1\.[012]\d*)\b", text)
    for m in decimal_matches:
        try:
            val = float(m)
            if 0.0 <= val <= 1.25:
                return val
        except ValueError:
            continue
    return None


def _clean_float(val: Any) -> Optional[float]:
    if val is None or val == "":
        return None
    if isinstance(val, (int, float)):
        if isinstance(val, float) and math.isnan(val):
            return None
        return float(val)
    try:
        return float(str(val).strip())
    except ValueError:
        return None


def _clean_int(val: Any) -> Optional[int]:
    f = _clean_float(val)
    return int(round(f)) if f is not None else None


def _clean_str(val: Any) -> Optional[str]:
    if val is None:
        return None
    if isinstance(val, float) and math.isnan(val):
        return None
    s = str(val).strip()
    return s if s else None


class ResilientEmbeddingFunction(EmbeddingFunction[Documents]):
    """
    Embedding function for ChromaDB that uses deterministic local feature-hashing
    over stemmed word unigrams, bigrams, and character trigrams, with optional
    Google Gemini embedding support.
    """

    def __init__(self, api_key: Optional[str] = None, dimension: int = 768):
        self.api_key = api_key or os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY")
        self.dimension = dimension

    @staticmethod
    def name() -> str:
        return "specsynth_resilient_embedding"

    def _embed_with_gemini(self, texts: list[str]) -> Optional[list[list[float]]]:
        if not self.api_key:
            return None

        for model_name in ["gemini-embedding-001", "text-embedding-004"]:
            url = (
                f"https://generativelanguage.googleapis.com/v1beta/models/"
                f"{model_name}:batchEmbedContents?key={self.api_key}"
            )
            requests_payload = [
                {
                    "model": f"models/{model_name}",
                    "content": {"parts": [{"text": t if t.strip() else " "}]},
                    "outputDimensionality": self.dimension,
                }
                for t in texts
            ]
            try:
                res = requests.post(
                    url,
                    json={"requests": requests_payload},
                    headers={"Content-Type": "application/json"},
                    timeout=30,
                )
                if res.status_code == 200:
                    data = res.json()
                    embeddings = [item["values"] for item in data.get("embeddings", [])]
                    if len(embeddings) == len(texts):
                        normalized = []
                        for vec in embeddings:
                            if len(vec) > self.dimension:
                                vec = vec[: self.dimension]
                            elif len(vec) < self.dimension:
                                vec = vec + [0.0] * (self.dimension - len(vec))
                            normalized.append(vec)
                        return normalized
            except Exception:
                continue
        return None

    def _embed_locally(self, texts: list[str]) -> list[list[float]]:
        stop_words = {
            "a", "an", "the", "and", "or", "for", "with", "in", "on", "at", "to", "from",
            "of", "by", "is", "are", "was", "were", "be", "that", "which", "show", "find",
            "me", "all", "products", "product", "spec", "specification", "source",
            "manufacturer", "model", "wall", "walls", "system", "systems",
        }
        generic_nouns = {"panel", "tile", "board", "sheet", "material", "unit"}

        def _stem(word: str) -> str:
            if len(word) > 4 and word.endswith("ies"):
                return word[:-3] + "y"
            if len(word) > 4 and word.endswith("es") and not word.endswith(("ses", "xes", "zes")):
                return word[:-1]
            if len(word) > 3 and word.endswith("s") and not word.endswith("ss"):
                return word[:-1]
            return word

        embeddings: list[list[float]] = []
        for text in texts:
            vec = [0.0] * self.dimension
            cleaned = re.sub(r"[^a-z0-9.\-/ ]+", " ", text.lower())
            raw_tokens = [t for t in cleaned.split() if t]
            tokens = [t for t in raw_tokens if t not in stop_words] or raw_tokens
            stems = [_stem(t) for t in tokens]

            feature_counts: dict[str, tuple[float, int]] = {}

            def _add_feat(key: str, base_w: float) -> None:
                if key in feature_counts:
                    w, cnt = feature_counts[key]
                    feature_counts[key] = (w, cnt + 1)
                else:
                    feature_counts[key] = (base_w, 1)

            for tok, st in zip(tokens, stems):
                w_scale = 0.6 if st in generic_nouns else 2.5
                _add_feat(f"w:{tok}", w_scale * 0.8)
                _add_feat(f"s:{st}", w_scale)

            for i in range(len(stems) - 1):
                _add_feat(f"b:{stems[i]}_{stems[i+1]}", 2.0)

            joined = " ".join(dict.fromkeys(stems))
            for i in range(max(0, len(joined) - 2)):
                _add_feat(f"c:{joined[i:i+3]}", 0.25)

            for feat, (base_w, cnt) in feature_counts.items():
                weight = base_w * (1.0 + 0.25 * math.log(cnt))
                digest = hashlib.blake2b(feat.encode("utf-8"), digest_size=8).digest()
                h = int.from_bytes(digest, "little")
                idx = h % self.dimension
                sign = 1.0 if ((h >> 32) & 1) == 0 else -1.0
                vec[idx] += sign * weight

            norm = math.sqrt(sum(v * v for v in vec))
            if norm > 0:
                vec = [v / norm for v in vec]
            else:
                vec[0] = 1.0
            embeddings.append(vec)
        return embeddings

    def __call__(self, input: Documents) -> Embeddings:
        texts = list(input)
        if not texts:
            return []
        if os.environ.get("SPECSYNTH_USE_GEMINI_EMBEDDINGS") == "1" and self.api_key:
            gemini_vecs = self._embed_with_gemini(texts)
            if gemini_vecs is not None:
                return gemini_vecs
        return self._embed_locally(texts)


class SQLiteStore:
    """
    Consolidated relational storage engine using SQLite (`specsynth.db`).
    Links:
      - `manufacturers`: Manufacturer identity & market info
      - `materials`: Component boards/insulation materials (TB, TBZ, TSH, etc.) + thermal/ML properties
      - `wall_assemblies`: Composite wall systems + all PDF Groups 01-12 & Excel/JSON fields
      - `assembly_layers`: Ordered board layers per wall assembly linking to `materials`
      - `swatches`: Extracted PDF figures/drawings linked to `wall_assemblies`
    """

    def __init__(self, db_path: str = DB_DEFAULT_PATH):
        self.db_path = db_path
        self._init_db()

    def _get_connection(self) -> sqlite3.Connection:
        conn = sqlite3.connect(self.db_path)
        conn.row_factory = sqlite3.Row
        conn.execute("PRAGMA foreign_keys = ON;")
        return conn

    def _init_db(self) -> None:
        with self._get_connection() as conn:
            # Handle migration from legacy prototype schema where swatches referenced product_id
            existing_swatch_cols = [
                r["name"] for r in conn.execute("PRAGMA table_info(swatches);").fetchall()
            ]
            if existing_swatch_cols and "assembly_id" not in existing_swatch_cols:
                conn.execute("DROP TABLE IF EXISTS swatches;")

            conn.executescript(
                """
                CREATE TABLE IF NOT EXISTS manufacturers (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT NOT NULL UNIQUE,
                    brand TEXT,
                    market TEXT,
                    contact TEXT,
                    website_url TEXT,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
                );

                CREATE TABLE IF NOT EXISTS materials (
                    material_code TEXT PRIMARY KEY,
                    manufacturer_id INTEGER,
                    name_en TEXT NOT NULL,
                    name_ja TEXT,
                    product_family TEXT,
                    product_type TEXT,
                    material_category_group TEXT,
                    material_family TEXT,
                    jis_standard TEXT,
                    non_combustible_cert TEXT,
                    thermal_conductivity_W_mK REAL,
                    lambda_declared_W_mK REAL,
                    lambda_design_W_mK REAL,
                    conductivity_scope TEXT,
                    conductivity_method TEXT,
                    density_kg_m3 REAL,
                    specific_heat_J_kgK REAL,
                    compressive_strength_kPa REAL,
                    tensile_strength_perpendicular_kPa REAL,
                    water_absorption_percent REAL,
                    vapour_resistance_factor_mu REAL,
                    water_vapour_permeability TEXT,
                    dimensional_stability TEXT,
                    reaction_to_fire TEXT,
                    euroclass_main TEXT,
                    smoke_class TEXT,
                    droplet_class TEXT,
                    gwp_a1_a3 REAL,
                    epd_available INTEGER,
                    epd_registration_id TEXT,
                    recycled_content_percent REAL,
                    renewable_content_percent REAL,
                    embodied_carbon_kgco2e REAL,
                    end_of_life_information TEXT,
                    price_per_m2 REAL,
                    price_currency TEXT,
                    price_date TEXT,
                    minimum_order_quantity TEXT,
                    availability TEXT,
                    verification_status TEXT DEFAULT 'PRELIMINARY',
                    data_quality_flag TEXT,
                    training_eligible INTEGER DEFAULT 0,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (manufacturer_id) REFERENCES manufacturers(id) ON DELETE SET NULL
                );

                CREATE TABLE IF NOT EXISTS wall_assemblies (
                    id TEXT PRIMARY KEY,
                    manufacturer_id INTEGER,
                    manufacturer TEXT,
                    brand TEXT,
                    category TEXT,
                    series TEXT,
                    name_en TEXT,
                    name_ja TEXT,
                    wall_type TEXT,
                    product_description TEXT,
                    product_type TEXT,
                    material_category_group TEXT,
                    material_family TEXT,
                    application TEXT,
                    market TEXT,
                    product_status TEXT DEFAULT 'ACTIVE',

                    -- Geometry & Variant info (Group 02 + JSON/Excel)
                    total_thickness_mm REAL,
                    weight_kg_m2_approx REAL,
                    length_mm REAL,
                    width_mm REAL,
                    facing_type TEXT,
                    edge_profile TEXT,
                    configuration TEXT,

                    -- Framing, Cavity & Layers (JSON/Excel)
                    face_layers TEXT,
                    board_alternative TEXT,
                    insulation TEXT,
                    insulation_material TEXT,
                    insulation_density_kg_m3 REAL,
                    insulation_thickness_mm REAL,
                    insulation_layers INTEGER,
                    adhesive TEXT,
                    joint TEXT,
                    stud TEXT,
                    runner TEXT,
                    stud_spacing_mm TEXT,
                    stud_arrangement TEXT,
                    spacer TEXT,
                    batten TEXT,

                    -- Thermal, Fire & Acoustic Performance (Groups 03-05 + JSON/Excel)
                    u_value_W_m2K REAL,
                    u_value_source TEXT,
                    thermal_conductivity_W_mK REAL,
                    thermal_resistance_m2K_W REAL,
                    temperature_reference_C REAL,
                    fire_resistance TEXT,
                    fire_certification TEXT,
                    reaction_to_fire TEXT,
                    euroclass_main TEXT,
                    smoke_class TEXT,
                    droplet_class TEXT,
                    sound_insulation_TLD REAL,
                    sound_certification TEXT,
                    sound_metric_note TEXT,
                    acoustic_rating TEXT,
                    nrc_numeric REAL,

                    -- Environmental & Certifications (Groups 06-07)
                    gwp_a1_a3 REAL,
                    epd_available INTEGER,
                    epd_registration_id TEXT,
                    embodied_carbon_kgco2e REAL,
                    ce_marking TEXT,
                    dop_available INTEGER,
                    dop_reference TEXT,
                    eta_reference TEXT,
                    acermi_reference TEXT,
                    epd_reference TEXT,
                    certification_validity TEXT,

                    -- Application & Commercial (Groups 09-10 + JSON/Excel)
                    use_cases TEXT,
                    primary_application TEXT,
                    secondary_application TEXT,
                    installation_method TEXT,
                    suitable_substrate TEXT,
                    installation_location TEXT,
                    moisture_exposure_class TEXT,
                    compatible_systems TEXT,
                    price_per_m2 REAL,
                    price_currency TEXT,
                    price_date TEXT,
                    availability TEXT,

                    -- Source, Provenance, ML & Quality (Groups 08, 11, 12 + JSON/Excel)
                    catalog_page INTEGER,
                    catalog_id TEXT,
                    source_url TEXT,
                    source_file TEXT,
                    source_citation TEXT,
                    source_name TEXT,
                    source_document TEXT,
                    source_publication_date TEXT,
                    source_access_date TEXT,
                    evidence_type TEXT,
                    verification_status TEXT DEFAULT 'PRELIMINARY',
                    confidence_score REAL,
                    confidence_level TEXT,
                    confidence_reasoning TEXT,
                    technical_notes TEXT,
                    data_quality_flag TEXT,
                    identity_status TEXT,
                    technical_status TEXT,
                    training_eligible INTEGER DEFAULT 0,
                    approval_status TEXT,
                    last_reviewed_date TEXT,
                    target_thermal_conductivity_W_mK REAL,

                    thumbnail TEXT,
                    raw_markdown TEXT,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (manufacturer_id) REFERENCES manufacturers(id) ON DELETE SET NULL
                );

                CREATE TABLE IF NOT EXISTS assembly_layers (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    assembly_id TEXT NOT NULL,
                    layer_order INTEGER NOT NULL,
                    position TEXT,
                    material_code TEXT,
                    material_name TEXT,
                    thickness_mm REAL,
                    note TEXT,
                    FOREIGN KEY (assembly_id) REFERENCES wall_assemblies(id) ON DELETE CASCADE,
                    FOREIGN KEY (material_code) REFERENCES materials(material_code) ON DELETE SET NULL
                );

                CREATE TABLE IF NOT EXISTS swatches (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    assembly_id TEXT NOT NULL,
                    image_path TEXT NOT NULL,
                    caption TEXT,
                    page_number INTEGER,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (assembly_id) REFERENCES wall_assemblies(id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS idx_walls_mfg ON wall_assemblies(manufacturer);
                CREATE INDEX IF NOT EXISTS idx_walls_thick ON wall_assemblies(total_thickness_mm);
                CREATE INDEX IF NOT EXISTS idx_walls_tld ON wall_assemblies(sound_insulation_TLD);
                CREATE INDEX IF NOT EXISTS idx_walls_uval ON wall_assemblies(u_value_W_m2K);
                CREATE INDEX IF NOT EXISTS idx_walls_fire ON wall_assemblies(fire_resistance);
                CREATE INDEX IF NOT EXISTS idx_walls_verif ON wall_assemblies(verification_status);
                CREATE INDEX IF NOT EXISTS idx_layers_asm ON assembly_layers(assembly_id);
                CREATE INDEX IF NOT EXISTS idx_swatches_asm ON swatches(assembly_id);
                """
            )

    def upsert_manufacturer(
        self,
        name: str,
        brand: Optional[str] = None,
        market: Optional[str] = None,
        contact: Optional[str] = None,
        website_url: Optional[str] = None,
    ) -> int:
        clean_name = name.strip()
        with self._get_connection() as conn:
            row = conn.execute(
                "SELECT id FROM manufacturers WHERE name = ?", (clean_name,)
            ).fetchone()
            if row:
                mfg_id = int(row["id"])
                conn.execute(
                    """
                    UPDATE manufacturers SET
                        brand = COALESCE(?, brand),
                        market = COALESCE(?, market),
                        contact = COALESCE(?, contact),
                        website_url = COALESCE(?, website_url)
                    WHERE id = ?
                    """,
                    (brand, market, contact, website_url, mfg_id),
                )
                return mfg_id
            cur = conn.execute(
                """
                INSERT INTO manufacturers (name, brand, market, contact, website_url)
                VALUES (?, ?, ?, ?, ?)
                """,
                (clean_name, brand, market, contact, website_url),
            )
            return int(cur.lastrowid)

    def upsert_material(self, mat_data: dict[str, Any]) -> str:
        """Inserts or updates a component material (e.g., TB, TBZ, TSH) in `materials`."""
        code = str(mat_data["material_code"]).strip()
        mfg_id = mat_data.get("manufacturer_id")
        if mfg_id is None and mat_data.get("manufacturer"):
            mfg_id = self.upsert_manufacturer(mat_data["manufacturer"])

        with self._get_connection() as conn:
            conn.execute(
                """
                INSERT INTO materials (
                    material_code, manufacturer_id, name_en, name_ja,
                    product_family, product_type, material_category_group, material_family,
                    jis_standard, non_combustible_cert,
                    thermal_conductivity_W_mK, lambda_declared_W_mK, lambda_design_W_mK,
                    conductivity_scope, conductivity_method,
                    density_kg_m3, specific_heat_J_kgK,
                    reaction_to_fire, euroclass_main,
                    verification_status, data_quality_flag, training_eligible
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(material_code) DO UPDATE SET
                    manufacturer_id = COALESCE(excluded.manufacturer_id, materials.manufacturer_id),
                    name_en = COALESCE(excluded.name_en, materials.name_en),
                    name_ja = COALESCE(excluded.name_ja, materials.name_ja),
                    product_family = COALESCE(excluded.product_family, materials.product_family),
                    product_type = COALESCE(excluded.product_type, materials.product_type),
                    material_category_group = COALESCE(excluded.material_category_group, materials.material_category_group),
                    material_family = COALESCE(excluded.material_family, materials.material_family),
                    jis_standard = COALESCE(excluded.jis_standard, materials.jis_standard),
                    non_combustible_cert = COALESCE(excluded.non_combustible_cert, materials.non_combustible_cert),
                    thermal_conductivity_W_mK = COALESCE(excluded.thermal_conductivity_W_mK, materials.thermal_conductivity_W_mK),
                    lambda_declared_W_mK = COALESCE(excluded.lambda_declared_W_mK, materials.lambda_declared_W_mK),
                    lambda_design_W_mK = COALESCE(excluded.lambda_design_W_mK, materials.lambda_design_W_mK),
                    conductivity_scope = COALESCE(excluded.conductivity_scope, materials.conductivity_scope),
                    conductivity_method = COALESCE(excluded.conductivity_method, materials.conductivity_method),
                    density_kg_m3 = COALESCE(excluded.density_kg_m3, materials.density_kg_m3),
                    specific_heat_J_kgK = COALESCE(excluded.specific_heat_J_kgK, materials.specific_heat_J_kgK),
                    reaction_to_fire = COALESCE(excluded.reaction_to_fire, materials.reaction_to_fire),
                    euroclass_main = COALESCE(excluded.euroclass_main, materials.euroclass_main),
                    verification_status = COALESCE(excluded.verification_status, materials.verification_status),
                    data_quality_flag = COALESCE(excluded.data_quality_flag, materials.data_quality_flag),
                    training_eligible = COALESCE(excluded.training_eligible, materials.training_eligible)
                """,
                (
                    code,
                    mfg_id,
                    mat_data.get("name_en") or code,
                    mat_data.get("name_ja"),
                    mat_data.get("product_family"),
                    mat_data.get("product_type") or "Gypsum / Building Board",
                    mat_data.get("material_category_group") or "Boards and panels",
                    mat_data.get("material_family") or "Gypsum",
                    mat_data.get("jis_standard") or mat_data.get("JIS"),
                    mat_data.get("non_combustible_cert"),
                    _clean_float(mat_data.get("thermal_conductivity_W_mK") or mat_data.get("lambda_assumed_W_mK")),
                    _clean_float(mat_data.get("lambda_declared_W_mK")),
                    _clean_float(mat_data.get("lambda_design_W_mK")),
                    mat_data.get("conductivity_scope"),
                    mat_data.get("conductivity_method"),
                    _clean_float(mat_data.get("density_kg_m3")),
                    _clean_float(mat_data.get("specific_heat_J_kgK")),
                    mat_data.get("reaction_to_fire"),
                    mat_data.get("euroclass_main"),
                    mat_data.get("verification_status") or "PRELIMINARY",
                    mat_data.get("data_quality_flag"),
                    1 if mat_data.get("training_eligible") else 0,
                ),
            )
        return code

    def get_all_materials(self) -> list[dict[str, Any]]:
        with self._get_connection() as conn:
            rows = conn.execute("SELECT * FROM materials ORDER BY material_code ASC").fetchall()
            return [dict(r) for r in rows]

    def upsert_wall_assembly(
        self,
        row_data: dict[str, Any],
        board_layers: Optional[list[dict[str, Any]]] = None,
        raw_markdown: Optional[str] = None,
    ) -> str:
        """
        Inserts or updates a wall assembly record in `wall_assemblies` and its
        ordered `assembly_layers`. Returns the string `assembly_id`.
        """
        mfg_name = _clean_str(row_data.get("manufacturer"))
        mfg_id = None
        if mfg_name:
            mfg_id = self.upsert_manufacturer(
                name=mfg_name,
                brand=_clean_str(row_data.get("brand")),
                market=_clean_str(row_data.get("market")),
            )

        # Generate deterministic ID if not provided (e.g. during PDF extraction)
        assembly_id = _clean_str(row_data.get("id"))
        if not assembly_id:
            seed = (
                _clean_str(row_data.get("name_en"))
                or _clean_str(row_data.get("source_file"))
                or "wall"
            )
            slug = re.sub(r"[^A-Za-z0-9]+", "-", seed).strip("-").upper()[:36]
            assembly_id = f"SPEC-{slug}" if slug else f"SPEC-{hashlib.md5(str(row_data).encode()).hexdigest()[:8].upper()}"

        nrc_numeric = _clean_float(row_data.get("nrc_numeric"))
        if nrc_numeric is None:
            nrc_numeric = parse_numeric_nrc(row_data.get("acoustic_rating"))

        cols_and_vals: dict[str, Any] = {
            "id": assembly_id,
            "manufacturer_id": mfg_id,
            "manufacturer": mfg_name,
            "brand": _clean_str(row_data.get("brand")),
            "category": _clean_str(row_data.get("category")),
            "series": _clean_str(row_data.get("series")),
            "name_en": _clean_str(row_data.get("name_en")) or _clean_str(row_data.get("product_name")),
            "name_ja": _clean_str(row_data.get("name_ja")),
            "wall_type": _clean_str(row_data.get("wall_type")),
            "product_description": _clean_str(row_data.get("product_description")),
            "product_type": _clean_str(row_data.get("product_type")) or "Wall Assembly",
            "material_category_group": _clean_str(row_data.get("material_category_group")) or "Wall Systems",
            "material_family": _clean_str(row_data.get("material_family")),
            "application": _clean_str(row_data.get("application")) or _clean_str(row_data.get("use_cases")),
            "market": _clean_str(row_data.get("market")),
            "product_status": _clean_str(row_data.get("product_status")) or "ACTIVE",
            "total_thickness_mm": _clean_float(row_data.get("total_thickness_mm")),
            "weight_kg_m2_approx": _clean_float(row_data.get("weight_kg_m2_approx")),
            "length_mm": _clean_float(row_data.get("length_mm")),
            "width_mm": _clean_float(row_data.get("width_mm")),
            "facing_type": _clean_str(row_data.get("facing_type")),
            "edge_profile": _clean_str(row_data.get("edge_profile")),
            "configuration": _clean_str(row_data.get("configuration")),
            "face_layers": _clean_str(row_data.get("face_layers")),
            "board_alternative": _clean_str(row_data.get("board_alternative")),
            "insulation": _clean_str(row_data.get("insulation")),
            "insulation_material": _clean_str(row_data.get("insulation_material")),
            "insulation_density_kg_m3": _clean_float(row_data.get("insulation_density_kg_m3")),
            "insulation_thickness_mm": _clean_float(row_data.get("insulation_thickness_mm")),
            "insulation_layers": _clean_int(row_data.get("insulation_layers")),
            "adhesive": _clean_str(row_data.get("adhesive")),
            "joint": _clean_str(row_data.get("joint")),
            "stud": _clean_str(row_data.get("stud")),
            "runner": _clean_str(row_data.get("runner")),
            "stud_spacing_mm": _clean_str(row_data.get("stud_spacing_mm")),
            "stud_arrangement": _clean_str(row_data.get("stud_arrangement")),
            "spacer": _clean_str(row_data.get("spacer")),
            "batten": _clean_str(row_data.get("batten")),
            "u_value_W_m2K": _clean_float(row_data.get("u_value_W_m2K")),
            "u_value_source": _clean_str(row_data.get("u_value_source")),
            "thermal_conductivity_W_mK": _clean_float(row_data.get("thermal_conductivity_W_mK")),
            "thermal_resistance_m2K_W": _clean_float(row_data.get("thermal_resistance_m2K_W")),
            "temperature_reference_C": _clean_float(row_data.get("temperature_reference_C")),
            "fire_resistance": _clean_str(row_data.get("fire_resistance")) or _clean_str(row_data.get("fire_classification")),
            "fire_certification": _clean_str(row_data.get("fire_certification")),
            "reaction_to_fire": _clean_str(row_data.get("reaction_to_fire")),
            "euroclass_main": _clean_str(row_data.get("euroclass_main")),
            "smoke_class": _clean_str(row_data.get("smoke_class")),
            "droplet_class": _clean_str(row_data.get("droplet_class")),
            "sound_insulation_TLD": _clean_float(row_data.get("sound_insulation_TLD")),
            "sound_certification": _clean_str(row_data.get("sound_certification")),
            "sound_metric_note": _clean_str(row_data.get("sound_metric_note")),
            "acoustic_rating": _clean_str(row_data.get("acoustic_rating")),
            "nrc_numeric": nrc_numeric,
            "gwp_a1_a3": _clean_float(row_data.get("gwp_a1_a3")),
            "epd_available": _clean_int(row_data.get("epd_available")),
            "epd_registration_id": _clean_str(row_data.get("epd_registration_id")),
            "embodied_carbon_kgco2e": _clean_float(row_data.get("embodied_carbon_kgco2e")),
            "ce_marking": _clean_str(row_data.get("ce_marking")),
            "dop_available": _clean_int(row_data.get("dop_available")),
            "dop_reference": _clean_str(row_data.get("dop_reference")),
            "eta_reference": _clean_str(row_data.get("eta_reference")),
            "acermi_reference": _clean_str(row_data.get("acermi_reference")),
            "epd_reference": _clean_str(row_data.get("epd_reference")),
            "certification_validity": _clean_str(row_data.get("certification_validity")),
            "use_cases": _clean_str(row_data.get("use_cases")),
            "primary_application": _clean_str(row_data.get("primary_application")) or _clean_str(row_data.get("use_cases")),
            "secondary_application": _clean_str(row_data.get("secondary_application")),
            "installation_method": _clean_str(row_data.get("installation_method")),
            "suitable_substrate": _clean_str(row_data.get("suitable_substrate")),
            "installation_location": _clean_str(row_data.get("installation_location")),
            "moisture_exposure_class": _clean_str(row_data.get("moisture_exposure_class")),
            "compatible_systems": _clean_str(row_data.get("compatible_systems")),
            "price_per_m2": _clean_float(row_data.get("price_per_m2")),
            "price_currency": _clean_str(row_data.get("price_currency")),
            "price_date": _clean_str(row_data.get("price_date")),
            "availability": _clean_str(row_data.get("availability")),
            "catalog_page": _clean_int(row_data.get("catalog_page")),
            "catalog_id": _clean_str(row_data.get("catalog_id")),
            "source_url": _clean_str(row_data.get("source_url")),
            "source_file": _clean_str(row_data.get("source_file")),
            "source_citation": _clean_str(row_data.get("source_citation")),
            "source_name": _clean_str(row_data.get("source_name")),
            "source_document": _clean_str(row_data.get("source_document")) or _clean_str(row_data.get("source_file")),
            "source_publication_date": _clean_str(row_data.get("source_publication_date")),
            "source_access_date": _clean_str(row_data.get("source_access_date")),
            "evidence_type": _clean_str(row_data.get("evidence_type")),
            "verification_status": _clean_str(row_data.get("verification_status")) or "PRELIMINARY",
            "confidence_score": _clean_float(row_data.get("confidence_score")),
            "confidence_level": _clean_str(row_data.get("confidence_level")),
            "confidence_reasoning": _clean_str(row_data.get("confidence_reasoning")),
            "technical_notes": _clean_str(row_data.get("technical_notes")),
            "data_quality_flag": _clean_str(row_data.get("data_quality_flag")),
            "identity_status": _clean_str(row_data.get("identity_status")),
            "technical_status": _clean_str(row_data.get("technical_status")),
            "training_eligible": 1 if row_data.get("training_eligible") else 0,
            "approval_status": _clean_str(row_data.get("approval_status")),
            "last_reviewed_date": _clean_str(row_data.get("last_reviewed_date")),
            "target_thermal_conductivity_W_mK": _clean_float(row_data.get("target_thermal_conductivity_W_mK")),
            "thumbnail": _clean_str(row_data.get("thumbnail")),
            "raw_markdown": _clean_str(raw_markdown),
        }

        col_names = list(cols_and_vals.keys())
        placeholders = ", ".join("?" for _ in col_names)
        update_set = ", ".join(
            f"{c} = excluded.{c}" for c in col_names if c != "id"
        )

        with self._get_connection() as conn:
            conn.execute(
                f"""
                INSERT INTO wall_assemblies ({", ".join(col_names)})
                VALUES ({placeholders})
                ON CONFLICT(id) DO UPDATE SET {update_set}, created_at = CURRENT_TIMESTAMP
                """,
                tuple(cols_and_vals[c] for c in col_names),
            )

            if board_layers is not None:
                conn.execute("DELETE FROM assembly_layers WHERE assembly_id = ?", (assembly_id,))
                # Pre-check existing material_codes so FK doesn't fail on unknown codes
                known_codes = {
                    r["material_code"]
                    for r in conn.execute("SELECT material_code FROM materials").fetchall()
                }
                for idx, layer in enumerate(board_layers):
                    mcode = _clean_str(layer.get("material_code"))
                    fk_code = mcode if mcode in known_codes else None
                    conn.execute(
                        """
                        INSERT INTO assembly_layers (
                            assembly_id, layer_order, position, material_code,
                            material_name, thickness_mm, note
                        ) VALUES (?, ?, ?, ?, ?, ?, ?)
                        """,
                        (
                            assembly_id,
                            idx + 1,
                            _clean_str(layer.get("position")),
                            fk_code,
                            _clean_str(layer.get("material")) or _clean_str(layer.get("material_name")) or mcode,
                            _clean_float(layer.get("thickness_mm")),
                            _clean_str(layer.get("note")),
                        ),
                    )

        return assembly_id

    def add_swatch(
        self,
        assembly_id: str,
        image_path: str,
        caption: Optional[str] = None,
        page_number: Optional[int] = None,
    ) -> int:
        with self._get_connection() as conn:
            cur = conn.execute(
                """
                INSERT INTO swatches (assembly_id, image_path, caption, page_number)
                VALUES (?, ?, ?, ?)
                """,
                (assembly_id, image_path, caption, page_number),
            )
            return int(cur.lastrowid)

    def _attach_relations(self, conn: sqlite3.Connection, wall: dict[str, Any]) -> dict[str, Any]:
        aid = wall["id"]
        layers = conn.execute(
            "SELECT * FROM assembly_layers WHERE assembly_id = ? ORDER BY layer_order ASC",
            (aid,),
        ).fetchall()
        swatches = conn.execute(
            "SELECT * FROM swatches WHERE assembly_id = ? ORDER BY id ASC",
            (aid,),
        ).fetchall()
        wall["board_layers"] = [dict(l) for l in layers]
        wall["swatches"] = [dict(s) for s in swatches]
        return wall

    def get_wall_by_id(self, assembly_id: str) -> Optional[dict[str, Any]]:
        with self._get_connection() as conn:
            row = conn.execute(
                "SELECT * FROM wall_assemblies WHERE id = ?", (assembly_id,)
            ).fetchone()
            if not row:
                return None
            return self._attach_relations(conn, dict(row))

    def get_walls_by_ids(self, assembly_ids: list[str]) -> list[dict[str, Any]]:
        if not assembly_ids:
            return []
        placeholders = ",".join("?" for _ in assembly_ids)
        with self._get_connection() as conn:
            rows = conn.execute(
                f"SELECT * FROM wall_assemblies WHERE id IN ({placeholders})",
                tuple(assembly_ids),
            ).fetchall()
            by_id = {r["id"]: self._attach_relations(conn, dict(r)) for r in rows}
        return [by_id[aid] for aid in assembly_ids if aid in by_id]

    def get_all_walls(self, include_raw_markdown: bool = False) -> list[dict[str, Any]]:
        with self._get_connection() as conn:
            rows = conn.execute(
                "SELECT * FROM wall_assemblies ORDER BY catalog_page ASC, id ASC"
            ).fetchall()
            results = []
            for r in rows:
                d = dict(r)
                if not include_raw_markdown:
                    d.pop("raw_markdown", None)
                results.append(self._attach_relations(conn, d))
            return results

    def filter_walls(
        self,
        max_thickness_mm: Optional[float] = None,
        min_thickness_mm: Optional[float] = None,
        min_tld: Optional[float] = None,
        max_u_value: Optional[float] = None,
        max_weight_kg_m2: Optional[float] = None,
        fire_resistance: Optional[str] = None,
        manufacturer: Optional[str] = None,
        use_case: Optional[str] = None,
        verification_status: Optional[str] = None,
    ) -> list[dict[str, Any]]:
        """Parametric SQL filter used by the REST API and Revit plugin."""
        clauses: list[str] = []
        params: list[Any] = []
        if max_thickness_mm is not None:
            clauses.append("total_thickness_mm <= ?")
            params.append(max_thickness_mm)
        if min_thickness_mm is not None:
            clauses.append("total_thickness_mm >= ?")
            params.append(min_thickness_mm)
        if min_tld is not None:
            clauses.append("sound_insulation_TLD >= ?")
            params.append(min_tld)
        if max_u_value is not None:
            clauses.append("u_value_W_m2K <= ?")
            params.append(max_u_value)
        if max_weight_kg_m2 is not None:
            clauses.append("weight_kg_m2_approx <= ?")
            params.append(max_weight_kg_m2)
        if fire_resistance:
            clauses.append("UPPER(fire_resistance) LIKE ?")
            params.append(f"%{fire_resistance.upper()}%")
        if manufacturer:
            clauses.append("UPPER(manufacturer) LIKE ?")
            params.append(f"%{manufacturer.upper()}%")
        if use_case:
            clauses.append("UPPER(use_cases) LIKE ?")
            params.append(f"%{use_case.upper()}%")
        if verification_status:
            clauses.append("UPPER(verification_status) = ?")
            params.append(verification_status.upper())

        where_sql = f"WHERE {' AND '.join(clauses)}" if clauses else ""
        with self._get_connection() as conn:
            rows = conn.execute(
                f"SELECT * FROM wall_assemblies {where_sql} ORDER BY sound_insulation_TLD DESC, total_thickness_mm ASC",
                tuple(params),
            ).fetchall()
            return [self._attach_relations(conn, dict(r)) for r in rows]

    def execute_readonly_sql(self, sql_query: str) -> list[dict[str, Any]]:
        cleaned = sql_query.strip().rstrip(";")
        if not re.match(r"^(SELECT|WITH)\b", cleaned, re.IGNORECASE):
            raise ValueError("Only SELECT or WITH read-only queries are permitted.")
        forbidden = re.search(
            r"\b(INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|ATTACH|DETACH|REPLACE|PRAGMA)\b",
            cleaned,
            re.IGNORECASE,
        )
        if forbidden:
            raise ValueError(f"Forbidden SQL keyword detected: {forbidden.group(1)}")

        with self._get_connection() as conn:
            conn.execute("PRAGMA query_only = ON;")
            try:
                rows = conn.execute(cleaned).fetchall()
                return [dict(r) for r in rows]
            finally:
                conn.execute("PRAGMA query_only = OFF;")

    def delete_wall(self, assembly_id: str) -> None:
        with self._get_connection() as conn:
            conn.execute("DELETE FROM wall_assemblies WHERE id = ?", (assembly_id,))

    def clear_all(self) -> None:
        with self._get_connection() as conn:
            conn.execute("DELETE FROM swatches;")
            conn.execute("DELETE FROM assembly_layers;")
            conn.execute("DELETE FROM wall_assemblies;")
            conn.execute("DELETE FROM materials;")
            conn.execute("DELETE FROM manufacturers;")


class ChromaStore:
    """
    Persistent ChromaDB handler for storing and querying cutsheet & catalog chunks
    linked to SQLite `assembly_id`.
    """

    def __init__(
        self,
        persist_dir: str = CHROMA_DEFAULT_PATH,
        collection_name: str = CHROMA_COLLECTION_NAME,
        api_key: Optional[str] = None,
    ):
        self.persist_dir = persist_dir
        self.collection_name = collection_name
        self.embedding_fn = ResilientEmbeddingFunction(api_key=api_key)
        self.client = chromadb.PersistentClient(path=self.persist_dir)
        self.collection = self.client.get_or_create_collection(
            name=self.collection_name,
            embedding_function=self.embedding_fn,
            metadata={"hnsw:space": "cosine"},
        )

    def upsert_assembly_chunks(
        self,
        assembly_id: str,
        chunks: list[str],
        base_metadata: Optional[dict[str, Any]] = None,
    ) -> int:
        self.delete_assembly_chunks(assembly_id)

        valid_chunks = [c.strip() for c in chunks if c and c.strip()]
        if not valid_chunks:
            return 0

        ids = [f"{assembly_id}__chunk_{i}" for i in range(len(valid_chunks))]
        metadatas: list[dict[str, Any]] = []

        clean_base: dict[str, Any] = {}
        if base_metadata:
            for k, v in base_metadata.items():
                if v is not None and isinstance(v, (str, int, float, bool)):
                    clean_base[k] = v
                elif v is not None:
                    clean_base[k] = str(v)

        for i, _ in enumerate(valid_chunks):
            meta = dict(clean_base)
            meta["assembly_id"] = str(assembly_id)
            meta["chunk_index"] = i
            metadatas.append(meta)

        self.collection.upsert(
            ids=ids,
            documents=valid_chunks,
            metadatas=metadatas,
        )
        return len(valid_chunks)

    def semantic_search(
        self,
        query: str,
        top_k: int = 5,
        where: Optional[dict[str, Any]] = None,
    ) -> list[dict[str, Any]]:
        total_count = self.collection.count()
        if total_count == 0 or not query.strip():
            return []

        n_results = min(top_k, total_count)
        query_kwargs: dict[str, Any] = {
            "query_texts": [query],
            "n_results": n_results,
        }
        if where:
            query_kwargs["where"] = where

        res = self.collection.query(**query_kwargs)
        ids = (res.get("ids") or [[]])[0]
        docs = (res.get("documents") or [[]])[0]
        metas = (res.get("metadatas") or [[]])[0]
        distances = (res.get("distances") or [[]])[0]

        hits: list[dict[str, Any]] = []
        for idx, chunk_id in enumerate(ids):
            meta = metas[idx] if idx < len(metas) and metas[idx] else {}
            dist = distances[idx] if idx < len(distances) and distances[idx] is not None else 0.0
            hits.append(
                {
                    "chunk_id": chunk_id,
                    "text": docs[idx] if idx < len(docs) else "",
                    "metadata": meta,
                    "assembly_id": meta.get("assembly_id"),
                    "distance": float(dist),
                    "similarity": round(max(0.0, 1.0 - float(dist)), 4),
                }
            )
        return hits

    def delete_assembly_chunks(self, assembly_id: str) -> None:
        try:
            self.collection.delete(where={"assembly_id": str(assembly_id)})
        except Exception:
            pass

    def clear_all(self) -> None:
        try:
            self.client.delete_collection(self.collection_name)
        except Exception:
            pass
        self.collection = self.client.get_or_create_collection(
            name=self.collection_name,
            embedding_function=self.embedding_fn,
            metadata={"hnsw:space": "cosine"},
        )


class StorageManager:
    """
    Unified facade combining SQLite (`SQLiteStore`) and ChromaDB (`ChromaStore`).
    """

    def __init__(
        self,
        db_path: str = DB_DEFAULT_PATH,
        chroma_path: str = CHROMA_DEFAULT_PATH,
        api_key: Optional[str] = None,
    ):
        self.sqlite = SQLiteStore(db_path=db_path)
        self.chroma = ChromaStore(persist_dir=chroma_path, api_key=api_key)

    def save_wall_with_chunks(
        self,
        row_data: dict[str, Any],
        chunks: list[str],
        board_layers: Optional[list[dict[str, Any]]] = None,
        raw_markdown: Optional[str] = None,
        swatches: Optional[list[dict[str, Any]]] = None,
    ) -> dict[str, Any]:
        assembly_id = self.sqlite.upsert_wall_assembly(
            row_data=row_data,
            board_layers=board_layers,
            raw_markdown=raw_markdown,
        )

        swatch_ids: list[int] = []
        if swatches:
            for sw in swatches:
                img_path = sw.get("image_path")
                if img_path:
                    sid = self.sqlite.add_swatch(
                        assembly_id=assembly_id,
                        image_path=img_path,
                        caption=sw.get("caption"),
                        page_number=sw.get("page_number"),
                    )
                    swatch_ids.append(sid)

        base_meta = {
            "source_file": row_data.get("source_file") or row_data.get("catalog_id") or "",
            "name_en": row_data.get("name_en") or row_data.get("product_name") or "",
            "manufacturer": row_data.get("manufacturer") or "",
            "category": row_data.get("category") or "",
            "fire_resistance": row_data.get("fire_resistance") or "",
        }
        num_chunks = self.chroma.upsert_assembly_chunks(
            assembly_id=assembly_id,
            chunks=chunks,
            base_metadata=base_meta,
        )

        return {
            "assembly_id": assembly_id,
            "chunks_indexed": num_chunks,
            "swatches_saved": len(swatch_ids),
        }

    def search_semantic_with_walls(
        self,
        query: str,
        top_k: int = 5,
        where: Optional[dict[str, Any]] = None,
    ) -> list[dict[str, Any]]:
        hits = self.chroma.semantic_search(query=query, top_k=top_k, where=where)
        if not hits:
            return []

        assembly_ids = list(
            dict.fromkeys(h["assembly_id"] for h in hits if h.get("assembly_id"))
        )
        walls_by_id = {
            w["id"]: w for w in self.sqlite.get_walls_by_ids(assembly_ids)
        }

        for h in hits:
            aid = h.get("assembly_id")
            h["wall"] = walls_by_id.get(aid) if aid else None
        return hits

    def export_revit_json(self, walls: Optional[list[dict[str, Any]]] = None) -> dict[str, Any]:
        """
        Exports stored wall assemblies and materials into the exact `yoshino_gypsum_walls.json`
        contract expected by the teammate's C# Revit plugin.
        """
        if walls is None:
            walls = self.sqlite.get_all_walls()
        materials = self.sqlite.get_all_materials()

        material_codes = {}
        for m in materials:
            material_codes[m["material_code"]] = {
                "name_en": m.get("name_en"),
                "name_ja": m.get("name_ja"),
                "JIS": m.get("jis_standard"),
                "non_combustible_cert": m.get("non_combustible_cert"),
                "lambda_assumed_W_mK": m.get("thermal_conductivity_W_mK"),
            }

        wall_entries = []
        for w in walls:
            layers_out = []
            for lyr in w.get("board_layers") or []:
                if lyr.get("note") and not lyr.get("material_code") and not lyr.get("position"):
                    layers_out.append({"note": lyr["note"]})
                else:
                    layers_out.append(
                        {
                            "position": lyr.get("position"),
                            "material_code": lyr.get("material_code"),
                            "material": lyr.get("material_name"),
                            "thickness_mm": lyr.get("thickness_mm"),
                        }
                    )

            insulation_obj = None
            if w.get("insulation_material") or (w.get("insulation") and w.get("insulation") != "none"):
                insulation_obj = {
                    "material": w.get("insulation_material") or w.get("insulation"),
                    "density_kg_m3": w.get("insulation_density_kg_m3"),
                    "thickness_mm": w.get("insulation_thickness_mm"),
                    "layers": w.get("insulation_layers"),
                }

            framing_obj = None
            if w.get("stud") or w.get("runner"):
                framing_obj = {
                    "stud": w.get("stud"),
                    "runner": w.get("runner"),
                    "spacing_mm": w.get("stud_spacing_mm"),
                    "arrangement": w.get("stud_arrangement"),
                }
                if w.get("spacer"):
                    framing_obj["spacer"] = w["spacer"]
                if w.get("batten"):
                    framing_obj["batten"] = w["batten"]

            wall_entries.append(
                {
                    "id": w["id"],
                    "manufacturer": w.get("manufacturer"),
                    "brand": w.get("brand"),
                    "category": w.get("category"),
                    "series": w.get("series"),
                    "name_ja": w.get("name_ja"),
                    "name_en": w.get("name_en"),
                    "wall_type": w.get("wall_type"),
                    "total_thickness_mm": w.get("total_thickness_mm"),
                    "weight_kg_m2_approx": w.get("weight_kg_m2_approx"),
                    "board_layers": layers_out,
                    "board_alternative": w.get("board_alternative"),
                    "insulation": insulation_obj,
                    "adhesive": w.get("adhesive"),
                    "joint": w.get("joint"),
                    "framing": framing_obj,
                    "fire_resistance": w.get("fire_resistance"),
                    "fire_certification": w.get("fire_certification"),
                    "sound_certification": w.get("sound_certification"),
                    "sound_insulation_TLD": w.get("sound_insulation_TLD"),
                    "sound_metric_note": w.get("sound_metric_note"),
                    "u_value_W_m2K": w.get("u_value_W_m2K"),
                    "u_value_source": w.get("u_value_source"),
                    "use_cases": w.get("use_cases"),
                    "catalog_page": w.get("catalog_page"),
                    "verification_status": w.get("verification_status"),
                    "confidence_level": w.get("confidence_level"),
                }
            )

        return {
            "metadata": {
                "dataset": "SpecSynth Wall Systems Catalog",
                "record_count": len(wall_entries),
                "units": {
                    "thickness": "mm",
                    "weight": "kg/m²",
                    "u_value": "W/(m²·K)",
                    "TLD": "dB-rating",
                },
                "material_codes": material_codes,
            },
            "walls": wall_entries,
        }

    def get_stats(self) -> dict[str, int]:
        walls = self.sqlite.get_all_walls()
        materials = self.sqlite.get_all_materials()
        swatch_count = sum(len(w.get("swatches", [])) for w in walls)
        chunk_count = self.chroma.collection.count()
        return {
            "walls": len(walls),
            "materials": len(materials),
            "swatches": swatch_count,
            "chunks": chunk_count,
        }

    def clear_all(self) -> None:
        self.sqlite.clear_all()
        self.chroma.clear_all()
