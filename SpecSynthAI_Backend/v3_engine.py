import os
import re
import json
import sqlite3
from pathlib import Path
from typing import Any, Literal, Optional

import chromadb
import requests
from pydantic import BaseModel, Field

from storage import ResilientEmbeddingFunction
from indexer import get_available_models
from staging_store import StagingStore


BASE_DIR = Path(__file__).resolve().parent
V3_DB_DEFAULT = str(BASE_DIR / "SpecSynth_Production_Catalogue_v3.0.sqlite")
CLUSTERS_DB_DEFAULT = str(BASE_DIR / "assembly_clusters.sqlite")
CHROMA_V3_DIR = str(BASE_DIR / "chroma_db_v3")
CHROMA_ASSEMBLIES_COLL = "v3_assemblies"
CHROMA_PRODUCTS_COLL = "v3_products"

MIN_SIMILARITY_THRESHOLD = 0.08


class V3RoutePlan(BaseModel):
    target_entity: Literal["assembly", "product", "unsupported_category"] = Field(
        description=(
            "'assembly' for wall systems, partitions, U-value/TLD/fire-rated wall queries; "
            "'product' for individual insulation boards, gypsum boards, or manufacturer materials; "
            "'unsupported_category' for non-wall/non-insulation items like plumbing fixtures, faucets, toilets, sinks, lighting, doors, windows."
        )
    )
    detected_category: str = Field(
        description="e.g., 'Wall Assembly', 'Thermal Insulation / Board', 'Plumbing Fixture', 'Door / Window', 'Lighting / Electrical'"
    )
    route: Literal["relational", "semantic", "hybrid", "unsupported_category", "no_match"] = Field(
        description="Retrieval path."
    )
    reasoning: str = Field(description="Brief explanation of why this category and route were chosen.")
    max_thickness_mm: Optional[float] = Field(default=None)
    min_thickness_mm: Optional[float] = Field(default=None)
    max_u_value: Optional[float] = Field(default=None)
    max_lambda: Optional[float] = Field(default=None)
    min_tld: Optional[float] = Field(default=None)
    max_mass_kg_m2: Optional[float] = Field(default=None)
    fire_resistance_contains: Optional[str] = Field(default=None)
    manufacturer_contains: Optional[str] = Field(default=None)
    assembly_class: Optional[str] = Field(default=None)
    semantic_query: Optional[str] = Field(default=None)


def _strip_markdown_markers(text: str) -> str:
    """Removes raw Markdown bold/italic/code markers for clean plain-text WPF display."""
    cleaned = re.sub(r"\*\*(.*?)\*\*", r"\1", text)
    cleaned = re.sub(r"(?<!\*)\*(?!\*)(.*?)(?<!\*)\*(?!\*)", r"\1", cleaned)
    cleaned = cleaned.replace("`", "")
    return cleaned.strip()


def _call_gemini(prompt: str, api_key: str, json_mode: bool = False, temperature: float = 0.0) -> str:
    models = get_available_models(api_key)
    priority = ["gemini-2.0-flash", "gemini-2.5-flash", "gemini-1.5-flash", "gemini-1.5-pro"]
    cascade = [m for m in priority if m in models] + [m for m in models if m not in priority]

    gen_cfg: dict[str, Any] = {"temperature": temperature}
    if json_mode:
        gen_cfg["responseMimeType"] = "application/json"

    payload = {"contents": [{"parts": [{"text": prompt}]}], "generationConfig": gen_cfg}
    headers = {"Content-Type": "application/json", "Connection": "close"}

    last_err: Optional[Exception] = None
    for model in cascade[:5]:
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={api_key}"
        try:
            with requests.Session() as sess:
                res = sess.post(url, headers=headers, json=payload, timeout=(8, 25))
            if res.status_code == 200:
                txt = res.json()["candidates"][0]["content"]["parts"][0]["text"].strip()
                if json_mode:
                    if txt.startswith("```json"):
                        txt = txt.split("```json")[1].split("```")[0].strip()
                    elif txt.startswith("```"):
                        txt = txt.split("```")[1].split("```")[0].strip()
                return txt
            elif res.status_code == 429:
                last_err = Exception(f"HTTP 429 ({model})")
                continue
            else:
                last_err = Exception(f"HTTP {res.status_code} ({model}): {res.text[:200]}")
        except Exception as err:
            last_err = err
            continue
    if last_err:
        raise last_err
    raise RuntimeError("No Gemini models available.")


def heuristic_v3_plan(user_query: str) -> V3RoutePlan:
    q = user_query.strip()
    ql = q.lower()

    # 1. Category Gate: detect non-wall / unsupported categories BEFORE any assembly search
    plumbing_kw = ("faucet", "tap", "sink", "lavatory", "toilet", "wc", "urinal", "shower", "plumbing", "valve", "toto", "spout")
    if any(re.search(rf"\b{kw}\b", ql) for kw in plumbing_kw):
        return V3RoutePlan(
            target_entity="unsupported_category",
            detected_category="Plumbing Fixture",
            route="unsupported_category",
            reasoning="Query targets plumbing fixtures, which are outside the v3.0 wall/insulation production catalogue.",
            semantic_query=q,
        )

    other_unsupported_kw = ("luminaire", "light fixture", "chiller", "hvac", "boiler", "elevator", "escalator", "door hardware", "carpet")
    if any(re.search(rf"\b{kw}\b", ql) for kw in other_unsupported_kw):
        return V3RoutePlan(
            target_entity="unsupported_category",
            detected_category="Non-Wall Building Product",
            route="unsupported_category",
            reasoning="Query targets a building product category not covered by the v3.0 wall/insulation production catalogue.",
            semantic_query=q,
        )

    # 2. Detect individual product vs. wall assembly intent
    product_kw = ("product", "board", "lambda", "conductivity", "kingspan", "rockwool", "knauf", "steico", "isover", "glasroc", "gyproc")
    assembly_kw = ("wall", "assembly", "assemblies", "partition", "envelope", "u-value", "u_value", "tld", "passive", "cluster", "layer")
    wants_product = any(re.search(rf"\b{kw}\b", ql) for kw in product_kw) and not any(
        re.search(rf"\b{kw}\b", ql) for kw in assembly_kw
    )

    max_thk = min_thk = max_u = max_lam = min_tld = max_mass = None
    fire_str = None

    m_thk = re.search(r"(?:thickness|thick|under|<=|max)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)\s*mm", ql)
    if m_thk:
        max_thk = float(m_thk.group(1))
    m_min_thk = re.search(r"(?:thickness|thick)\s*(?:>=|>|at least|min|over|above)\s*(\d+(?:\.\d+)?)\s*mm", ql)
    if m_min_thk:
        min_thk = float(m_min_thk.group(1))

    m_u = re.search(r"(?:u[\s_-]?value)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)", ql)
    if m_u:
        max_u = float(m_u.group(1))

    m_lam = re.search(r"(?:lambda|conductivity)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)", ql)
    if m_lam:
        max_lam = float(m_lam.group(1))

    m_tld = re.search(r"(?:tld|sound|acoustic|db)\s*(?:>=|>|at least|min|above|over)?\s*(\d+(?:\.\d+)?)", ql)
    if m_tld:
        min_tld = float(m_tld.group(1))

    m_mass = re.search(r"(?:weight|mass)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)", ql)
    if m_mass:
        max_mass = float(m_mass.group(1))

    if re.search(r"\b(1\s*hour|60\s*min|fire[\s-]*rated|耐火)\b", ql):
        fire_str = "1 hour"

    has_numeric = any(x is not None for x in (max_thk, min_thk, max_u, max_lam, min_tld, max_mass, fire_str))
    semantic_words = [
        "hotel", "apartment", "hospital", "school", "studio", "cinema", "shaft", "stairwell",
        "wood", "gypsum", "pir", "mineral wool", "glass wool", "stone wool", "external",
        "party wall", "partition", "timber", "brick", "concrete", "yoshino", "kingspan", "steico",
        "passive", "slim", "compact", "manufacturer", "insulation",
    ]
    has_sem = any(w in ql for w in semantic_words)

    if has_numeric and has_sem:
        route: Literal["relational", "semantic", "hybrid"] = "hybrid"
    elif has_numeric:
        route = "relational"
    else:
        route = "semantic"

    return V3RoutePlan(
        target_entity="product" if wants_product else "assembly",
        detected_category="Thermal Insulation / Board" if wants_product else "Wall Assembly",
        route=route,
        reasoning="Classified category intent and extracted parametric constraints.",
        max_thickness_mm=max_thk,
        min_thickness_mm=min_thk,
        max_u_value=max_u,
        max_lambda=max_lam,
        min_tld=min_tld,
        max_mass_kg_m2=max_mass,
        fire_resistance_contains=fire_str,
        semantic_query=q,
    )


class V3CatalogueEngine:
    """
    Category-aware read-only query & RAG engine over:
      - `SpecSynth_Production_Catalogue_v3.0.sqlite` (assemblies + products + clusters)
      - `StagingStore` (newly extracted PDF cutsheets awaiting review)
    """

    def __init__(
        self,
        db_path: str = V3_DB_DEFAULT,
        clusters_db_path: str = CLUSTERS_DB_DEFAULT,
        chroma_dir: str = CHROMA_V3_DIR,
        staging_store: Optional[StagingStore] = None,
        api_key: Optional[str] = None,
    ):
        self.db_path = db_path
        self.clusters_db_path = clusters_db_path
        self.chroma_dir = chroma_dir
        self.staging = staging_store
        self.api_key = api_key or os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY")
        self.embedding_fn = ResilientEmbeddingFunction(api_key=self.api_key)
        self.client = chromadb.PersistentClient(path=self.chroma_dir)
        self.assemblies_coll = self.client.get_or_create_collection(
            name=CHROMA_ASSEMBLIES_COLL,
            embedding_function=self.embedding_fn,
            metadata={"hnsw:space": "cosine"},
        )
        self.products_coll = self.client.get_or_create_collection(
            name=CHROMA_PRODUCTS_COLL,
            embedding_function=self.embedding_fn,
            metadata={"hnsw:space": "cosine"},
        )

    def _connect_ro(self) -> sqlite3.Connection:
        uri = f"file:{Path(self.db_path).as_posix()}?mode=ro"
        conn = sqlite3.connect(uri, uri=True)
        conn.row_factory = sqlite3.Row
        return conn

    def get_stats(self) -> dict[str, Any]:
        with self._connect_ro() as conn:
            assemblies_cnt = conn.execute("SELECT COUNT(*) FROM assemblies").fetchone()[0]
            products_cnt = conn.execute("SELECT COUNT(*) FROM products").fetchone()[0]
            variants_cnt = conn.execute("SELECT COUNT(*) FROM product_variants").fetchone()[0]
            mfg_cnt = conn.execute("SELECT COUNT(*) FROM manufacturers").fetchone()[0]
        return {
            "assemblies": int(assemblies_cnt),
            "products": int(products_cnt),
            "variants": int(variants_cnt),
            "manufacturers": int(mfg_cnt),
            "chroma_chunks": int(self.assemblies_coll.count()),
            "chroma_product_chunks": int(self.products_coll.count()),
            "db_path": self.db_path,
        }

    def fetch_all_assemblies_summary(self) -> list[dict[str, Any]]:
        with self._connect_ro() as conn:
            rows = conn.execute(
                """
                SELECT
                    a.assembly_id, a.assembly_class, a.assembly_name, a.manufacturer_id,
                    m.manufacturer_name, a.system_reference, a.application, a.description,
                    a.total_thickness_mm, a.framing, a.data_status, a.source_id, a.notes,
                    s.source_name, s.document_title
                FROM assemblies a
                LEFT JOIN manufacturers m ON a.manufacturer_id = m.manufacturer_id
                LEFT JOIN sources s ON a.source_id = s.source_id
                ORDER BY a.assembly_id ASC
                """
            ).fetchall()

            perf_rows = conn.execute(
                "SELECT assembly_id, metric, value, value_text FROM assembly_performance"
            ).fetchall()

        perf_by_asm: dict[str, dict[str, Any]] = {}
        for pr in perf_rows:
            aid = pr["assembly_id"]
            bucket = perf_by_asm.setdefault(aid, {})
            metric, val, val_txt = pr["metric"], pr["value"], pr["value_text"]
            if metric == "U_value" and "u_value_W_m2K" not in bucket:
                bucket["u_value_W_m2K"] = val
            elif metric == "R_total" and "r_total_m2K_W" not in bucket:
                bucket["r_total_m2K_W"] = val
            elif metric == "sound_TLD" and "sound_tld_dB" not in bucket:
                bucket["sound_tld_dB"] = val
            elif metric == "mass_per_area" and "mass_kg_m2" not in bucket:
                bucket["mass_kg_m2"] = val
            elif metric == "fire_resistance" and "fire_resistance" not in bucket:
                bucket["fire_resistance"] = val_txt or (str(val) if val is not None else None)

        cluster_by_asm: dict[str, dict[str, Any]] = {}
        if os.path.exists(self.clusters_db_path):
            with sqlite3.connect(self.clusters_db_path) as cconn:
                cconn.row_factory = sqlite3.Row
                for cr in cconn.execute(
                    "SELECT assembly_id, cluster_id, cluster_label FROM assembly_clusters"
                ).fetchall():
                    cluster_by_asm[cr["assembly_id"]] = dict(cr)

        results: list[dict[str, Any]] = []
        for r in rows:
            d = dict(r)
            p = perf_by_asm.get(d["assembly_id"], {})
            c = cluster_by_asm.get(d["assembly_id"], {})
            d["u_value_W_m2K"] = p.get("u_value_W_m2K")
            d["r_total_m2K_W"] = p.get("r_total_m2K_W")
            d["sound_tld_dB"] = p.get("sound_tld_dB")
            d["mass_kg_m2"] = p.get("mass_kg_m2")
            d["fire_resistance"] = p.get("fire_resistance")
            d["cluster_id"] = c.get("cluster_id")
            d["cluster_label"] = c.get("cluster_label")
            results.append(d)
        return results

    def fetch_all_products_summary(self) -> list[dict[str, Any]]:
        with self._connect_ro() as conn:
            rows = conn.execute(
                """
                SELECT
                    p.product_id, p.product_name, p.product_code, p.product_description,
                    p.intended_use, p.data_status, p.product_url,
                    m.manufacturer_name, mf.family_name AS material_family,
                    mc.category_name AS material_category,
                    MIN(tp.numeric_value) AS min_lambda_W_mK
                FROM products p
                LEFT JOIN manufacturers m ON p.manufacturer_id = m.manufacturer_id
                LEFT JOIN material_families mf ON p.material_family_id = mf.material_family_id
                LEFT JOIN material_categories mc ON mf.category_id = mc.category_id
                LEFT JOIN technical_properties tp
                    ON p.product_id = tp.product_id
                    AND tp.property_name = 'thermal_conductivity'
                    AND tp.valid_to IS NULL
                GROUP BY p.product_id
                ORDER BY p.product_id ASC
                """
            ).fetchall()
        return [dict(r) for r in rows]

    def get_clusters(self) -> list[dict[str, Any]]:
        if not os.path.exists(self.clusters_db_path):
            return []
        with sqlite3.connect(self.clusters_db_path) as cconn:
            cconn.row_factory = sqlite3.Row
            return [
                dict(r)
                for r in cconn.execute(
                    "SELECT * FROM cluster_profiles ORDER BY cluster_id ASC"
                ).fetchall()
            ]

    def ensure_chroma_indexed(self, batch_size: int = 500) -> int:
        # 1. Verify Assembly Index Freshness by exact ID set
        assemblies = self.fetch_all_assemblies_summary()
        expected_asm_ids = {a["assembly_id"] for a in assemblies}
        existing_asm_ids = set(self.assemblies_coll.get(include=[])["ids"]) if self.assemblies_coll.count() > 0 else set()

        if expected_asm_ids != existing_asm_ids and assemblies:
            docs, ids, metas = [], [], []
            for a in assemblies:
                aid = a["assembly_id"]
                text = (
                    f"Assembly: {a.get('assembly_name') or aid} ({aid}) | "
                    f"Cluster: [C{a.get('cluster_id')}] {a.get('cluster_label') or ''} | "
                    f"Class: {a.get('assembly_class') or ''} | "
                    f"Manufacturer: {a.get('manufacturer_name') or 'Generic/Computed'} | "
                    f"Application: {a.get('application') or ''} | "
                    f"Thickness: {a.get('total_thickness_mm')} mm | U-value: {a.get('u_value_W_m2K')} | "
                    f"Sound TLD: {a.get('sound_tld_dB')} | Fire: {a.get('fire_resistance') or ''}"
                )
                ids.append(aid)
                docs.append(text)
                metas.append(
                    {
                        "assembly_id": aid,
                        "assembly_class": a.get("assembly_class") or "",
                        "data_status": a.get("data_status") or "",
                    }
                )
            for start in range(0, len(ids), batch_size):
                self.assemblies_coll.upsert(
                    ids=ids[start : start + batch_size],
                    documents=docs[start : start + batch_size],
                    metadatas=metas[start : start + batch_size],
                )

        # 2. Verify Product Index Freshness by exact ID set
        products = self.fetch_all_products_summary()
        expected_prod_ids = {p["product_id"] for p in products}
        existing_prod_ids = set(self.products_coll.get(include=[])["ids"]) if self.products_coll.count() > 0 else set()

        if expected_prod_ids != existing_prod_ids and products:
            p_docs, p_ids, p_metas = [], [], []
            for p in products:
                pid = p["product_id"]
                text = (
                    f"Product: {p.get('product_name')} ({pid}) | "
                    f"Manufacturer: {p.get('manufacturer_name') or ''} | "
                    f"Category: {p.get('material_category') or ''} / {p.get('material_family') or ''} | "
                    f"Intended Use: {p.get('intended_use') or ''} | "
                    f"Description: {p.get('product_description') or ''} | "
                    f"Lambda: {p.get('min_lambda_W_mK')} W/(m*K)"
                )
                p_ids.append(pid)
                p_docs.append(text)
                p_metas.append({"product_id": pid, "data_status": p.get("data_status") or ""})
            for start in range(0, len(p_ids), batch_size):
                self.products_coll.upsert(
                    ids=p_ids[start : start + batch_size],
                    documents=p_docs[start : start + batch_size],
                    metadatas=p_metas[start : start + batch_size],
                )

        return self.assemblies_coll.count()

    def get_assembly_detail(self, assembly_id: str) -> Optional[dict[str, Any]]:
        with self._connect_ro() as conn:
            row = conn.execute(
                """
                SELECT a.*, m.manufacturer_name, s.source_name, s.document_title, s.source_url
                FROM assemblies a
                LEFT JOIN manufacturers m ON a.manufacturer_id = m.manufacturer_id
                LEFT JOIN sources s ON a.source_id = s.source_id
                WHERE a.assembly_id = ?
                """,
                (assembly_id,),
            ).fetchone()
            if not row:
                return None

            layers = conn.execute(
                """
                SELECT
                    al.*,
                    pv.variant_name,
                    p.product_name,
                    pm.manufacturer_name AS layer_manufacturer
                FROM assembly_layers al
                LEFT JOIN product_variants pv ON al.variant_id = pv.variant_id
                LEFT JOIN products p ON pv.product_id = p.product_id
                LEFT JOIN manufacturers pm ON p.manufacturer_id = pm.manufacturer_id
                WHERE al.assembly_id = ?
                ORDER BY al.layer_index ASC
                """,
                (assembly_id,),
            ).fetchall()

            perf = conn.execute(
                "SELECT * FROM assembly_performance WHERE assembly_id = ?",
                (assembly_id,),
            ).fetchall()

        resolved_layers = []
        for l in layers:
            ld = dict(l)
            if not ld.get("material_description"):
                parts = [
                    x for x in [ld.get("layer_manufacturer"), ld.get("product_name"), ld.get("variant_name")] if x
                ]
                ld["material_description"] = " — ".join(parts) if parts else (ld.get("variant_id") or ld.get("layer_role") or "Material Layer")
            resolved_layers.append(ld)

        d = dict(row)
        d["layers"] = resolved_layers
        d["performance"] = [dict(p) for p in perf]
        return d

    def plan_route(self, user_query: str, api_key: Optional[str] = None) -> V3RoutePlan:
        # Always run deterministic category gate first so plumbing/non-wall queries are never misrouted
        heuristic = heuristic_v3_plan(user_query)
        if heuristic.target_entity == "unsupported_category":
            return heuristic

        active_key = api_key or self.api_key
        if not active_key:
            return heuristic

        schema_json = json.dumps(V3RoutePlan.model_json_schema(), indent=2)
        prompt = f"""
        Classify this architect's query for SpecSynth v3.0.
        Return ONLY valid JSON matching:
        {schema_json}

        Rules:
        - The v3.0 production catalogue ONLY contains Wall Assemblies and Thermal Insulation / Board Products.
        - If the query asks for plumbing fixtures (faucet, sink, toilet), lighting, doors, windows, or HVAC, set target_entity='unsupported_category' and route='unsupported_category'.
        - If asking for an individual insulation/gypsum product or lambda value, set target_entity='product'.
        - Otherwise set target_entity='assembly'.

        QUERY: {user_query}
        """
        try:
            raw = _call_gemini(prompt, api_key=active_key, json_mode=True, temperature=0.0)
            plan = V3RoutePlan.model_validate_json(raw)
            if not plan.semantic_query:
                plan.semantic_query = user_query
            return plan
        except Exception:
            return heuristic

    def query(
        self,
        user_query: str,
        api_key: Optional[str] = None,
        top_k: int = 12,
    ) -> dict[str, Any]:
        self.ensure_chroma_indexed()
        active_key = api_key or self.api_key
        plan = self.plan_route(user_query, api_key=active_key)

        # 1. Handle unsupported category explicitly (check staging first, NEVER fall back to walls!)
        if plan.target_entity == "unsupported_category":
            staged_hits = (
                self.staging.search_staged(user_query, category=plan.detected_category, top_k=top_k)
                if self.staging
                else []
            )
            if staged_hits:
                staged_cards = [
                    {
                        "assembly_id": s["id"],
                        "assembly_name": s["product_name"],
                        "assembly_class": f"STAGED_{s['category'].upper().replace(' ', '_')}",
                        "manufacturer_name": s.get("manufacturer") or "Unknown",
                        "data_status": f"STAGING · {s['verification_status']}",
                        "cluster_label": f"Staged: {s['category']} (Model {s.get('model_number') or 'N/A'})",
                        "similarity": s.get("similarity"),
                    }
                    for s in staged_hits
                ]
                return {
                    "query": user_query,
                    "route": "staging_match",
                    "detected_category": plan.detected_category,
                    "routing_reasoning": plan.reasoning,
                    "count": len(staged_cards),
                    "answer": (
                        f"Category '{plan.detected_category}' is not in the v3.0 production catalogue, "
                        f"but found {len(staged_cards)} matching extracted record(s) in Staging (NEEDS REVIEW)."
                    ),
                    "assemblies": staged_cards,
                }

            return {
                "query": user_query,
                "route": "unsupported_category",
                "detected_category": plan.detected_category,
                "routing_reasoning": plan.reasoning,
                "count": 0,
                "answer": (
                    f"Unsupported category ('{plan.detected_category}'): The v3.0 production catalogue currently covers "
                    f"Wall Assemblies and Thermal Insulation/Board products only. "
                    f"Upload a {plan.detected_category} PDF cutsheet above to stage and inspect it."
                ),
                "assemblies": [],
            }

        # 2. Product-level search
        if plan.target_entity == "product":
            products = self.fetch_all_products_summary()
            p_by_id = {p["product_id"]: p for p in products}
            n_fetch = min(max(top_k * 3, 20), max(1, self.products_coll.count()))
            cres = self.products_coll.query(query_texts=[plan.semantic_query or user_query], n_results=n_fetch)
            pids = (cres.get("ids") or [[]])[0]
            pdists = (cres.get("distances") or [[]])[0]

            matched_prods = []
            for pid, dist in zip(pids, pdists):
                sim = round(max(0.0, 1.0 - float(dist)), 4)
                if sim < MIN_SIMILARITY_THRESHOLD:
                    continue
                p = p_by_id.get(pid)
                if not p:
                    continue
                if plan.max_lambda is not None and (p.get("min_lambda_W_mK") is None or p["min_lambda_W_mK"] > plan.max_lambda):
                    continue
                matched_prods.append(
                    {
                        "assembly_id": pid,
                        "assembly_name": p.get("product_name") or pid,
                        "assembly_class": "PRODUCT",
                        "manufacturer_name": p.get("manufacturer_name") or "Unknown",
                        "u_value_W_m2K": p.get("min_lambda_W_mK"),
                        "data_status": p.get("data_status") or "PRELIMINARY",
                        "cluster_label": p.get("material_family") or p.get("material_category") or "Product",
                        "similarity": sim,
                    }
                )
                if len(matched_prods) >= top_k:
                    break

            if not matched_prods:
                return {
                    "query": user_query,
                    "route": "no_match",
                    "detected_category": plan.detected_category,
                    "routing_reasoning": plan.reasoning,
                    "count": 0,
                    "answer": "No matching products met the relevance or lambda criteria in the v3.0 catalogue.",
                    "assemblies": [],
                }

            return {
                "query": user_query,
                "route": plan.route,
                "detected_category": plan.detected_category,
                "routing_reasoning": plan.reasoning,
                "count": len(matched_prods),
                "answer": _strip_markdown_markers(
                    f"Found {len(matched_prods)} matching product(s) in the v3.0 catalogue:\n"
                    + "\n".join(
                        f"• {m['assembly_name']} [{m['assembly_id']}] ({m['manufacturer_name']}) — λ={m.get('u_value_W_m2K') or 'N/A'} · {m['data_status']}"
                        for m in matched_prods[:5]
                    )
                ),
                "assemblies": matched_prods,
            }

        # 3. Wall Assembly search
        all_assemblies = self.fetch_all_assemblies_summary()
        by_id = {a["assembly_id"]: a for a in all_assemblies}

        filtered_ids: set[str] = set()
        has_parametric = any(
            x is not None
            for x in (
                plan.max_thickness_mm,
                plan.min_thickness_mm,
                plan.max_u_value,
                plan.min_tld,
                plan.max_mass_kg_m2,
                plan.fire_resistance_contains,
                plan.manufacturer_contains,
                plan.assembly_class,
            )
        )
        if has_parametric:
            for a in all_assemblies:
                if plan.max_thickness_mm is not None and (a.get("total_thickness_mm") is None or a["total_thickness_mm"] > plan.max_thickness_mm):
                    continue
                if plan.min_thickness_mm is not None and (a.get("total_thickness_mm") is None or a["total_thickness_mm"] < plan.min_thickness_mm):
                    continue
                if plan.max_u_value is not None and (a.get("u_value_W_m2K") is None or a["u_value_W_m2K"] > plan.max_u_value):
                    continue
                if plan.min_tld is not None and (a.get("sound_tld_dB") is None or a["sound_tld_dB"] < plan.min_tld):
                    continue
                if plan.max_mass_kg_m2 is not None and (a.get("mass_kg_m2") is None or a["mass_kg_m2"] > plan.max_mass_kg_m2):
                    continue
                if plan.fire_resistance_contains and plan.fire_resistance_contains.lower() not in str(a.get("fire_resistance") or "").lower():
                    continue
                if plan.manufacturer_contains and plan.manufacturer_contains.lower() not in str(a.get("manufacturer_name") or "").lower():
                    continue
                if plan.assembly_class and str(a.get("assembly_class") or "").upper() != plan.assembly_class.upper():
                    continue
                filtered_ids.add(a["assembly_id"])

        sem_q = plan.semantic_query or user_query
        n_fetch = min(max(top_k * 5, 50), max(1, self.assemblies_coll.count()))
        chroma_res = self.assemblies_coll.query(query_texts=[sem_q], n_results=n_fetch)
        c_ids = (chroma_res.get("ids") or [[]])[0]
        c_dists = (chroma_res.get("distances") or [[]])[0]

        matched_walls: list[dict[str, Any]] = []
        seen: set[str] = set()

        if has_parametric:
            for cid, dist in zip(c_ids, c_dists):
                if cid in filtered_ids and cid not in seen:
                    seen.add(cid)
                    item = dict(by_id[cid])
                    item["similarity"] = round(max(0.0, 1.0 - float(dist)), 4)
                    matched_walls.append(item)
                    if len(matched_walls) >= top_k:
                        break
            if len(matched_walls) < top_k:
                for aid in filtered_ids:
                    if aid not in seen:
                        seen.add(aid)
                        matched_walls.append(dict(by_id[aid]))
                        if len(matched_walls) >= top_k:
                            break
        else:
            for cid, dist in zip(c_ids, c_dists):
                sim = round(max(0.0, 1.0 - float(dist)), 4)
                if sim < MIN_SIMILARITY_THRESHOLD:
                    continue
                if cid in by_id and cid not in seen:
                    seen.add(cid)
                    item = dict(by_id[cid])
                    item["similarity"] = sim
                    matched_walls.append(item)
                    if len(matched_walls) >= top_k:
                        break

        if not matched_walls:
            return {
                "query": user_query,
                "route": "no_match",
                "detected_category": plan.detected_category,
                "routing_reasoning": plan.reasoning,
                "count": 0,
                "answer": "No wall assemblies met the relevance or parametric criteria in the v3.0 catalogue.",
                "assemblies": [],
            }

        # Synthesize using ONLY the exact matched_walls list, stripped of Markdown markers
        if active_key:
            compact = [
                {
                    "assembly_id": w["assembly_id"],
                    "assembly_name": w["assembly_name"],
                    "manufacturer": w.get("manufacturer_name") or "Computed Template (Unverified)",
                    "total_thickness_mm": w.get("total_thickness_mm"),
                    "u_value_W_m2K": w.get("u_value_W_m2K"),
                    "sound_tld_dB": w.get("sound_tld_dB"),
                    "fire_resistance": w.get("fire_resistance"),
                    "data_status": w.get("data_status"),
                }
                for w in matched_walls[:top_k]
            ]
            try:
                raw_ans = _call_gemini(
                    f"Summarize ONLY these {len(compact)} returned SpecSynth v3.0 wall assemblies for '{user_query}' in plain text (NO markdown asterisks, cite assembly_id, thickness, U-value, and note PRELIMINARY status if present):\n{json.dumps(compact, indent=2)}",
                    api_key=active_key,
                    json_mode=False,
                    temperature=0.1,
                )
                answer = _strip_markdown_markers(raw_ans)
            except Exception:
                answer = self._format_local_summary(matched_walls, plan.route)
        else:
            answer = self._format_local_summary(matched_walls, plan.route)

        return {
            "query": user_query,
            "route": plan.route,
            "detected_category": plan.detected_category,
            "routing_reasoning": plan.reasoning,
            "total_filtered": len(filtered_ids) if has_parametric else len(matched_walls),
            "count": len(matched_walls),
            "answer": answer,
            "assemblies": matched_walls,
        }

    @staticmethod
    def _format_local_summary(walls: list[dict[str, Any]], route: str) -> str:
        lines = [f"Found {len(walls)} matching assembly(s) via {route.upper()} search:"]
        for w in walls[:5]:
            thk = f"{w['total_thickness_mm']} mm" if w.get("total_thickness_mm") is not None else "N/A"
            uval = f"U={w['u_value_W_m2K']}" if w.get("u_value_W_m2K") is not None else "U=N/A"
            tld = f"TLD={w['sound_tld_dB']} dB" if w.get("sound_tld_dB") is not None else ""
            fire = w.get("fire_resistance") or ""
            status = w.get("data_status") or "PRELIMINARY"
            extras = ", ".join(p for p in [thk, uval, tld, fire, status] if p)
            lines.append(f"• {w['assembly_name']} [{w['assembly_id']}] — {extras}")
        if any(w.get("data_status") == "PRELIMINARY" for w in walls):
            lines.append("Note: PRELIMINARY records are hypothetical baseline combinations pending ThermalEngine verification.")
        return "\n".join(lines)
