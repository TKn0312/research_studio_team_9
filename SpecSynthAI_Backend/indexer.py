import os
import re
import json
import time
import math
import tempfile
from datetime import date
from pathlib import Path
from typing import Any, BinaryIO, Optional, Union

import pandas as pd
import requests
from pydantic import BaseModel, Field
from docling.document_converter import DocumentConverter, PdfFormatOption
from docling.datamodel.base_models import InputFormat
from docling.datamodel.pipeline_options import PdfPipelineOptions

from storage import StorageManager, parse_numeric_nrc


SWATCHES_DEFAULT_DIR = "extracted_swatches"


# ==========================================
# 1. Pydantic Extraction Schema (Wall Assemblies + PDF Groups 01-12)
# ==========================================
class BoardLayerSchema(BaseModel):
    position: Optional[str] = Field(default=None, description="e.g., face_1_outer, face_1_inner, layer_1")
    material_code: Optional[str] = Field(default=None, description="Short material code e.g., TB, TBZ, TSH")
    material: Optional[str] = Field(default=None, description="Full material name")
    thickness_mm: Optional[float] = Field(default=None, description="Layer thickness in mm")
    note: Optional[str] = Field(default=None, description="Optional note for special lining")


class WallAssemblyExtraction(BaseModel):
    id: Optional[str] = Field(default=None, description="Catalog ID / assembly code if present")
    manufacturer: Optional[str] = Field(default=None, description="Manufacturer or brand company")
    brand: Optional[str] = Field(default=None, description="Brand line")
    category: Optional[str] = Field(default=None, description="Wall system category")
    series: Optional[str] = Field(default=None, description="Product series or family")
    name_en: Optional[str] = Field(default=None, description="Product or wall system name (English)")
    name_ja: Optional[str] = Field(default=None, description="Product or wall system name (Japanese, if any)")
    wall_type: Optional[str] = Field(default=None, description="e.g., double-sided drywall partition, shaft wall")
    total_thickness_mm: Optional[float] = Field(default=None, description="Total assembly thickness in mm")
    weight_kg_m2_approx: Optional[float] = Field(default=None, description="Approximate areal weight in kg/m2")
    face_layers: Optional[str] = Field(default=None, description="Summary of board layers e.g., 'face_1_outer: TSH 9.5mm | ...'")
    board_layers: list[BoardLayerSchema] = Field(default_factory=list, description="Structured board layers")
    insulation: Optional[str] = Field(default=None, description="Cavity insulation description or 'none'")
    adhesive: Optional[str] = Field(default=None, description="Adhesive or damping compound")
    joint: Optional[str] = Field(default=None, description="Joint treatment / reveal spec")
    stud: Optional[str] = Field(default=None, description="Stud profile e.g., C-65x45x0.4-0.8")
    runner: Optional[str] = Field(default=None, description="Runner profile")
    stud_spacing_mm: Optional[str] = Field(default=None, description="Stud spacing in mm")
    stud_arrangement: Optional[str] = Field(default=None, description="e.g., staggered, common, double row")
    fire_resistance: Optional[str] = Field(default=None, description="Fire resistance rating e.g., '1 hour'")
    fire_certification: Optional[str] = Field(default=None, description="Fire cert ID e.g., FP060NP-0473-1")
    reaction_to_fire: Optional[str] = Field(default=None, description="Euroclass or ASTM E84 reaction-to-fire")
    sound_insulation_TLD: Optional[float] = Field(default=None, description="Sound insulation TLD / STC numeric dB rating")
    sound_certification: Optional[str] = Field(default=None, description="Sound certification ID e.g., SOI-0260")
    acoustic_rating: Optional[str] = Field(default=None, description="Acoustic rating string (NRC/STC/TLD)")
    u_value_W_m2K: Optional[float] = Field(default=None, description="Thermal transmittance U-value in W/(m2*K)")
    u_value_source: Optional[str] = Field(default=None, description="Whether U-value is published or calculated")
    use_cases: Optional[str] = Field(default=None, description="Recommended building spaces / applications")
    catalog_page: Optional[int] = Field(default=None, description="Page number in catalog")
    catalog_id: Optional[str] = Field(default=None, description="Catalog reference ID")
    source_url: Optional[str] = Field(default=None, description="Source URL if present")
    source_citation: Optional[str] = Field(default=None, description="Page or section citation")
    confidence_score: Optional[float] = Field(default=None, description="Confidence score 0.0 to 1.0")
    confidence_reasoning: Optional[str] = Field(default=None, description="Brief justification for confidence level")


# ==========================================
# 2. Resilient Gemini Extraction Engine
# ==========================================
_MODELS_CACHE: dict[str, list[str]] = {}
_CONVERTER_CACHE: dict[bool, DocumentConverter] = {}


def get_available_models(api_key: str) -> list[str]:
    """Dynamically fetches active text-generation models, excluding slow preview/audio/TTS/embedding/image models."""
    cache_key = api_key[-8:] if api_key else "default"
    if cache_key in _MODELS_CACHE:
        return _MODELS_CACHE[cache_key]

    url = f"https://generativelanguage.googleapis.com/v1beta/models?key={api_key}"
    try:
        res = requests.get(url, timeout=8)
        if res.status_code == 200:
            data = res.json()
            valid_models = []
            for m in data.get("models", []):
                name = m.get("name", "").replace("models/", "")
                methods = m.get("supportedGenerationMethods", [])

                if "generateContent" in methods:
                    if not any(
                        bad in name.lower()
                        for bad in [
                            "tts", "audio", "embed", "imagen", "vision",
                            "aqa", "bisect", "thinking", "exp", "gemma", "learnlm",
                        ]
                    ):
                        valid_models.append(name)

            if valid_models:
                _MODELS_CACHE[cache_key] = valid_models
                return valid_models
    except Exception:
        pass

    return [
        "gemini-2.0-flash",
        "gemini-2.5-flash",
        "gemini-1.5-flash",
        "gemini-1.5-pro",
    ]


def extract_wall_assembly(
    markdown_text: str,
    source_name: str,
    api_key: str,
    thumb_uri: Optional[str] = None,
) -> dict[str, Any]:
    """
    Calls the Gemini model cascade to extract a structured `WallAssemblyExtraction` from Docling markdown.
    """
    trimmed_text = markdown_text[:7000]
    schema_template = json.dumps(WallAssemblyExtraction.model_json_schema(), indent=2)

    prompt = f"""
    Extract architectural wall assembly / construction product attributes from this specification document ({source_name}).
    Return ONLY a valid JSON object matching this schema:
    {schema_template}

    Rules:
    - Do NOT invent or impute numeric values. If a property is missing, return null.
    - Keep reaction-to-fire classifications (e.g. Euroclass, ASTM E84) separate from fire resistance ratings (e.g. '1 hour').
    - Convert thickness to mm (`total_thickness_mm`) and weight to kg/m2 (`weight_kg_m2_approx`) where clearly stated.
    - Populate `board_layers` and `face_layers` if layered construction is described.

    DOCUMENT TEXT:
    {trimmed_text}
    """

    discovered_models = get_available_models(api_key)
    priority = [
        "gemini-2.0-flash",
        "gemini-2.5-flash",
        "gemini-1.5-flash",
        "gemini-1.5-flash-latest",
        "gemini-1.5-flash-8b",
        "gemini-1.5-pro",
    ]

    active_cascade = [m for m in priority if m in discovered_models]
    for m in discovered_models:
        if m not in active_cascade and len(active_cascade) < 5:
            active_cascade.append(m)

    last_error: Optional[Exception] = None

    for model_name in active_cascade[:5]:
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{model_name}:generateContent?key={api_key}"
        payload = {
            "contents": [{"parts": [{"text": prompt}]}],
            "generationConfig": {
                "responseMimeType": "application/json",
                "temperature": 0.0,
            },
        }
        headers = {"Content-Type": "application/json", "Connection": "close"}

        for _ in range(2):
            try:
                with requests.Session() as session:
                    response = session.post(url, headers=headers, json=payload, timeout=(8, 25))

                if response.status_code == 200:
                    data = response.json()
                    raw_text = data["candidates"][0]["content"]["parts"][0]["text"].strip()
                    if raw_text.startswith("```json"):
                        raw_text = raw_text.split("```json")[1].split("```")[0].strip()
                    elif raw_text.startswith("```"):
                        raw_text = raw_text.split("```")[1].split("```")[0].strip()

                    parsed_obj = WallAssemblyExtraction.model_validate_json(raw_text)
                    row_dict = parsed_obj.model_dump()
                    row_dict["thumbnail"] = thumb_uri
                    row_dict["source_file"] = source_name
                    row_dict["source_name"] = "PDF Technical Cutsheet"
                    row_dict["source_document"] = source_name
                    row_dict["source_access_date"] = date.today().isoformat()
                    row_dict["evidence_type"] = "MANUFACTURER_DATASHEET"

                    conf = row_dict.get("confidence_score")
                    if conf is not None:
                        row_dict["confidence_level"] = "HIGH" if conf >= 0.85 else ("MEDIUM" if conf >= 0.6 else "LOW")
                        row_dict["verification_status"] = "PARTIALLY_VERIFIED" if conf >= 0.7 else "PRELIMINARY"
                    else:
                        row_dict["verification_status"] = "PRELIMINARY"

                    if row_dict.get("nrc_numeric") is None:
                        row_dict["nrc_numeric"] = parse_numeric_nrc(row_dict.get("acoustic_rating"))
                    return row_dict

                elif response.status_code == 503:
                    last_error = Exception(f"HTTP 503 ({model_name}): capacity busy.")
                    time.sleep(1)
                    continue
                elif response.status_code == 429:
                    last_error = Exception(f"HTTP 429 ({model_name}): rate limit reached.")
                    break
                else:
                    last_error = Exception(f"HTTP {response.status_code} ({model_name}): {response.text}")
                    break

            except Exception as err:
                last_error = err
                break

    if last_error:
        raise last_error
    raise RuntimeError("No Gemini models available for extraction.")


# ==========================================
# 3. Helpers for Layer Parsing & Chunking
# ==========================================
def parse_face_layers_string(face_layers_str: Optional[str]) -> list[dict[str, Any]]:
    """
    Parses a serialized `face_layers` string like:
      "face_1_outer: TSH 9.5mm | face_1_inner: TBZ 21mm | plus 1 additional ..."
    into structured `board_layers` dicts.
    """
    if not face_layers_str or not str(face_layers_str).strip():
        return []
    layers: list[dict[str, Any]] = []
    parts = [p.strip() for p in str(face_layers_str).split("|") if p.strip()]
    for part in parts:
        m = re.match(r"^([^:]+):\s*([A-Za-z0-9-]+)\s+([\d.]+)\s*mm$", part)
        if m:
            layers.append(
                {
                    "position": m.group(1).strip(),
                    "material_code": m.group(2).strip(),
                    "material": m.group(2).strip(),
                    "thickness_mm": float(m.group(3)),
                }
            )
        else:
            layers.append({"note": part})
    return layers


def format_face_layers_summary(board_layers: list[dict[str, Any]]) -> Optional[str]:
    """Formats structured `board_layers` back into the exact Excel/CSV `face_layers` string."""
    if not board_layers:
        return None
    parts: list[str] = []
    for lyr in board_layers:
        if lyr.get("note") and not lyr.get("material_code"):
            parts.append(str(lyr["note"]))
        else:
            pos = lyr.get("position") or "layer"
            code = lyr.get("material_code") or lyr.get("material") or ""
            thk = lyr.get("thickness_mm")
            thk_str = f"{int(thk) if isinstance(thk, float) and thk.is_integer() else thk}mm" if thk is not None else ""
            parts.append(f"{pos}: {code} {thk_str}".strip())
    return " | ".join(parts) if parts else None


def format_insulation_summary(insulation_obj: Optional[dict[str, Any]]) -> str:
    """Formats JSON `insulation` dict back into the exact Excel/CSV `insulation` string."""
    if not insulation_obj:
        return "none"
    mat = insulation_obj.get("material") or ""
    dens = insulation_obj.get("density_kg_m3")
    thk = insulation_obj.get("thickness_mm")
    lyrs = insulation_obj.get("layers")
    dens_str = f"{int(dens) if isinstance(dens, float) and dens.is_integer() else dens}kg/m3" if dens is not None else ""
    thk_str = f"{int(thk) if isinstance(thk, float) and thk.is_integer() else thk}mm" if thk is not None else ""
    lyr_str = f"x{lyrs}" if lyrs is not None else ""
    return " ".join(p for p in [mat, dens_str, thk_str, lyr_str] if p).strip() or "none"


def build_wall_text_for_embedding(wall: dict[str, Any]) -> str:
    """Builds a rich semantic document string for ChromaDB indexing from a wall row."""
    lines = [
        f"ID: {wall.get('id', '')}",
        f"Name: {wall.get('name_en') or ''} ({wall.get('name_ja') or ''})",
        f"Manufacturer: {wall.get('manufacturer') or ''} | Brand: {wall.get('brand') or ''} | Series: {wall.get('series') or ''}",
        f"Category: {wall.get('category') or ''}",
        f"Wall Type: {wall.get('wall_type') or ''}",
        f"Thickness: {wall.get('total_thickness_mm')} mm | Weight: {wall.get('weight_kg_m2_approx')} kg/m2",
        f"Fire Resistance: {wall.get('fire_resistance') or ''} (Cert: {wall.get('fire_certification') or ''})",
        f"Sound Insulation TLD: {wall.get('sound_insulation_TLD')} dB (Cert: {wall.get('sound_certification') or ''})",
        f"U-value: {wall.get('u_value_W_m2K')} W/(m2*K)",
        f"Face Layers: {wall.get('face_layers') or ''}",
        f"Insulation: {wall.get('insulation') or 'none'}",
        f"Framing: Stud {wall.get('stud') or ''}, Runner {wall.get('runner') or ''}, Spacing {wall.get('stud_spacing_mm') or ''} mm, Arrangement {wall.get('stud_arrangement') or ''}",
        f"Joint & Adhesive: {wall.get('joint') or ''} | {wall.get('adhesive') or ''}",
        f"Use Cases / Applications: {wall.get('use_cases') or ''}",
    ]
    return "\n".join(lines)


def chunk_markdown(
    markdown_text: str,
    row_metadata: Optional[dict[str, Any]] = None,
    max_chars: int = 900,
    overlap_chars: int = 120,
) -> list[str]:
    if not markdown_text or not markdown_text.strip():
        return []

    header_parts = []
    if row_metadata:
        if row_metadata.get("name_en") or row_metadata.get("product_name"):
            header_parts.append(f"Wall: {row_metadata.get('name_en') or row_metadata.get('product_name')}")
        if row_metadata.get("manufacturer"):
            header_parts.append(f"Manufacturer: {row_metadata['manufacturer']}")
        if row_metadata.get("id"):
            header_parts.append(f"ID: {row_metadata['id']}")
        if row_metadata.get("source_file"):
            header_parts.append(f"Source: {row_metadata['source_file']}")
    context_prefix = f"[{' | '.join(header_parts)}]\n" if header_parts else ""

    blocks = [b.strip() for b in re.split(r"\n(?=#{1,4}\s)|\n\s*\n", markdown_text) if b.strip()]
    raw_chunks: list[str] = []
    current_buf = ""

    for block in blocks:
        if not current_buf:
            current_buf = block
        elif len(current_buf) + 2 + len(block) <= max_chars:
            current_buf = f"{current_buf}\n\n{block}"
        else:
            raw_chunks.append(current_buf)
            tail = current_buf[-overlap_chars:].strip() if overlap_chars > 0 and len(current_buf) > overlap_chars else ""
            current_buf = f"{tail}\n{block}".strip() if tail else block

        while len(current_buf) > max_chars * 1.5:
            slice_part = current_buf[:max_chars]
            raw_chunks.append(slice_part)
            current_buf = current_buf[max_chars - overlap_chars :].strip()

    if current_buf:
        raw_chunks.append(current_buf)

    return [f"{context_prefix}{c}" for c in raw_chunks if c.strip()]


# ==========================================
# 4. Docling PDF + Swatch/Image Extractor
# ==========================================
def parse_pdf_with_docling(
    pdf_source: Union[str, Path, bytes, BinaryIO],
    source_name: str,
    extract_images: bool = False,
    swatches_dir: str = SWATCHES_DEFAULT_DIR,
) -> dict[str, Any]:
    temp_pdf_path: Optional[str] = None
    try:
        if isinstance(pdf_source, (str, Path)) and os.path.exists(str(pdf_source)):
            pdf_path = str(pdf_source)
        else:
            fd, temp_pdf_path = tempfile.mkstemp(suffix=f"_{Path(source_name).name}")
            os.close(fd)
            if isinstance(pdf_source, bytes):
                raw_bytes = pdf_source
            elif hasattr(pdf_source, "getbuffer"):
                raw_bytes = bytes(pdf_source.getbuffer())
            elif hasattr(pdf_source, "read"):
                raw_bytes = pdf_source.read()
            else:
                raise TypeError(f"Unsupported pdf_source type: {type(pdf_source)}")
            with open(temp_pdf_path, "wb") as f:
                f.write(raw_bytes)
            pdf_path = temp_pdf_path

        conv_result = None
        if extract_images:
            try:
                if True not in _CONVERTER_CACHE:
                    pipeline_opts = PdfPipelineOptions()
                    pipeline_opts.generate_picture_images = True
                    pipeline_opts.generate_page_images = False
                    _CONVERTER_CACHE[True] = DocumentConverter(
                        format_options={
                            InputFormat.PDF: PdfFormatOption(pipeline_options=pipeline_opts)
                        }
                    )
                conv_result = _CONVERTER_CACHE[True].convert(pdf_path)
            except Exception:
                conv_result = None

        if conv_result is None:
            if False not in _CONVERTER_CACHE:
                _CONVERTER_CACHE[False] = DocumentConverter()
            conv_result = _CONVERTER_CACHE[False].convert(pdf_path)

        doc = conv_result.document
        md_text = doc.export_to_markdown()

        swatches: list[dict[str, Any]] = []
        thumbnail_path: Optional[str] = None

        if extract_images and hasattr(doc, "pictures") and doc.pictures:
            os.makedirs(swatches_dir, exist_ok=True)
            safe_stem = re.sub(r"[^a-zA-Z0-9_-]+", "_", Path(source_name).stem)

            for idx, pic in enumerate(doc.pictures):
                try:
                    pil_img = None
                    if hasattr(pic, "get_image"):
                        pil_img = pic.get_image(doc)
                    elif hasattr(pic, "image") and pic.image is not None and hasattr(pic.image, "pil_image"):
                        pil_img = pic.image.pil_image

                    if pil_img is not None:
                        img_filename = f"{safe_stem}_fig_{idx + 1}.png"
                        img_out_path = os.path.join(swatches_dir, img_filename)
                        pil_img.save(img_out_path, format="PNG")

                        page_no = None
                        if hasattr(pic, "prov") and pic.prov:
                            page_no = getattr(pic.prov[0], "page_no", None)

                        caption_text = None
                        if hasattr(pic, "caption_text"):
                            try:
                                caption_text = pic.caption_text(doc)
                            except Exception:
                                caption_text = None

                        swatches.append(
                            {
                                "image_path": img_out_path,
                                "caption": caption_text or f"Extracted figure {idx + 1} from {source_name}",
                                "page_number": page_no,
                            }
                        )
                        if thumbnail_path is None:
                            thumbnail_path = img_out_path
                except Exception:
                    continue

        return {
            "markdown": md_text,
            "swatches": swatches,
            "thumbnail": thumbnail_path,
        }
    finally:
        if temp_pdf_path and os.path.exists(temp_pdf_path):
            try:
                os.remove(temp_pdf_path)
            except OSError:
                pass


# ==========================================
# 5. Unified Dual-Write Indexer (PDF + Excel/CSV + JSON)
# ==========================================
class SpecIndexer:
    """
    Coordinates:
      - Live PDF cutsheet ingestion (Docling + Gemini -> SQLite + ChromaDB)
      - Bulk Excel/CSV wall catalog import (-> SQLite + ChromaDB)
      - Bulk JSON wall catalog import (e.g., yoshino_gypsum_walls.json -> SQLite + ChromaDB)
    """

    def __init__(
        self,
        storage: Optional[StorageManager] = None,
        api_key: Optional[str] = None,
        swatches_dir: str = SWATCHES_DEFAULT_DIR,
    ):
        self.api_key = api_key or os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY")
        self.storage = storage or StorageManager(api_key=self.api_key)
        self.swatches_dir = swatches_dir

    def ingest_markdown(
        self,
        markdown_text: str,
        source_name: str,
        api_key: Optional[str] = None,
        swatches: Optional[list[dict[str, Any]]] = None,
        thumbnail: Optional[str] = None,
        pre_extracted_row: Optional[dict[str, Any]] = None,
    ) -> dict[str, Any]:
        active_key = api_key or self.api_key
        if pre_extracted_row is not None:
            row_dict = dict(pre_extracted_row)
            row_dict.setdefault("source_file", source_name)
            if thumbnail and not row_dict.get("thumbnail"):
                row_dict["thumbnail"] = thumbnail
        else:
            if not active_key:
                raise ValueError("A Google AI Studio API Key is required for Gemini extraction.")
            row_dict = extract_wall_assembly(
                markdown_text=markdown_text,
                source_name=source_name,
                api_key=active_key,
                thumb_uri=thumbnail,
            )

        board_layers = row_dict.pop("board_layers", None)
        if board_layers is None and row_dict.get("face_layers"):
            board_layers = parse_face_layers_string(row_dict.get("face_layers"))

        chunks = chunk_markdown(markdown_text, row_metadata=row_dict)
        write_stats = self.storage.save_wall_with_chunks(
            row_data=row_dict,
            chunks=chunks,
            board_layers=board_layers,
            raw_markdown=markdown_text,
            swatches=swatches,
        )

        stored_wall = self.storage.sqlite.get_wall_by_id(write_stats["assembly_id"])
        return {
            "assembly_id": write_stats["assembly_id"],
            "row": stored_wall or row_dict,
            "chunks_indexed": write_stats["chunks_indexed"],
            "swatches_saved": write_stats["swatches_saved"],
        }

    def ingest_pdf(
        self,
        pdf_source: Union[str, Path, bytes, BinaryIO],
        source_name: str,
        api_key: Optional[str] = None,
        extract_images: bool = False,
    ) -> dict[str, Any]:
        parsed = parse_pdf_with_docling(
            pdf_source=pdf_source,
            source_name=source_name,
            extract_images=extract_images,
            swatches_dir=self.swatches_dir,
        )
        return self.ingest_markdown(
            markdown_text=parsed["markdown"],
            source_name=source_name,
            api_key=api_key,
            swatches=parsed["swatches"],
            thumbnail=parsed["thumbnail"],
        )

    def ingest_excel_or_csv(
        self,
        file_source: Union[str, Path, bytes, BinaryIO],
        source_name: str = "catalog.xlsx",
    ) -> dict[str, Any]:
        """
        Bulk-imports a wall catalog Excel (.xlsx) or CSV (.csv) into SQLite + ChromaDB,
        preserving all 27 original columns and setting provenance/quality metadata.
        """
        lower_name = source_name.lower()
        if lower_name.endswith(".csv"):
            df = pd.read_csv(file_source)
        else:
            df = pd.read_excel(file_source)

        today_str = date.today().isoformat()
        imported_count = 0
        chunks_total = 0

        for _, series_row in df.iterrows():
            raw_dict = {
                k: (None if (isinstance(v, float) and math.isnan(v)) else v)
                for k, v in series_row.to_dict().items()
            }

            row_data = dict(raw_dict)
            row_data["source_file"] = source_name
            row_data["source_name"] = f"Manufacturer Catalog ({raw_dict.get('catalog_id') or source_name})"
            row_data["source_document"] = source_name
            row_data["source_access_date"] = today_str
            row_data["evidence_type"] = "MANUFACTURER_CATALOG"
            row_data["verification_status"] = "PARTIALLY_VERIFIED"
            row_data["confidence_level"] = "HIGH"
            row_data["confidence_score"] = 0.95
            row_data["data_quality_flag"] = (
                "INDICATIVE_U_VALUE"
                if "calculated" in str(raw_dict.get("u_value_source") or "").lower()
                else "CATALOG_VERIFIED"
            )
            row_data["training_eligible"] = (
                1 if raw_dict.get("u_value_W_m2K") is not None else 0
            )

            # Parse insulation subfields if present
            ins_str = str(raw_dict.get("insulation") or "")
            if ins_str and ins_str.lower() != "none":
                row_data["insulation_material"] = ins_str
                dens_m = re.search(r"([\d.]+)\s*kg/m3", ins_str, re.IGNORECASE)
                thk_m = re.search(r"([\d.]+)\s*mm", ins_str, re.IGNORECASE)
                lyr_m = re.search(r"x(\d+)", ins_str, re.IGNORECASE)
                if dens_m:
                    row_data["insulation_density_kg_m3"] = float(dens_m.group(1))
                if thk_m:
                    row_data["insulation_thickness_mm"] = float(thk_m.group(1))
                if lyr_m:
                    row_data["insulation_layers"] = int(lyr_m.group(1))

            board_layers = parse_face_layers_string(raw_dict.get("face_layers"))
            embed_text = build_wall_text_for_embedding(row_data)

            res = self.storage.save_wall_with_chunks(
                row_data=row_data,
                chunks=[embed_text],
                board_layers=board_layers,
                raw_markdown=embed_text,
            )
            imported_count += 1
            chunks_total += res["chunks_indexed"]

        return {
            "imported_walls": imported_count,
            "chunks_indexed": chunks_total,
            "source_file": source_name,
        }

    def ingest_json_catalog(
        self,
        json_source: Union[str, Path, bytes, dict[str, Any]],
        source_name: str = "catalog.json",
    ) -> dict[str, Any]:
        """
        Bulk-imports a `yoshino_gypsum_walls.json` format catalog:
          1. Populates `materials` from `metadata.material_codes`.
          2. Populates `wall_assemblies`, `assembly_layers`, and ChromaDB chunks from `walls`.
        """
        if isinstance(json_source, dict):
            payload = json_source
        elif isinstance(json_source, (str, Path)) and os.path.exists(str(json_source)):
            with open(json_source, "r", encoding="utf-8") as f:
                payload = json.load(f)
            source_name = Path(json_source).name
        elif isinstance(json_source, bytes):
            payload = json.loads(json_source.decode("utf-8"))
        elif isinstance(json_source, str):
            payload = json.loads(json_source)
        else:
            raise TypeError(f"Unsupported json_source type: {type(json_source)}")

        metadata = payload.get("metadata") or {}
        src_cat = metadata.get("source_catalog") or {}
        catalog_id = src_cat.get("catalog_id")
        source_url = src_cat.get("url")
        pub_date = src_cat.get("published")
        today_str = date.today().isoformat()

        # 1. Index component materials from metadata.material_codes
        materials_indexed = 0
        material_codes = metadata.get("material_codes") or {}
        for code, minfo in material_codes.items():
            self.storage.sqlite.upsert_material(
                {
                    "material_code": code,
                    "name_en": minfo.get("name_en"),
                    "name_ja": minfo.get("name_ja"),
                    "jis_standard": minfo.get("JIS"),
                    "non_combustible_cert": minfo.get("non_combustible_cert"),
                    "thermal_conductivity_W_mK": minfo.get("lambda_assumed_W_mK"),
                    "conductivity_scope": "assumed_generic",
                    "verification_status": "PARTIALLY_VERIFIED",
                    "data_quality_flag": "ASSUMED_LAMBDA",
                }
            )
            materials_indexed += 1

        # 2. Index wall assemblies
        walls_imported = 0
        chunks_total = 0
        for w in payload.get("walls") or []:
            framing = w.get("framing") or {}
            ins = w.get("insulation")
            board_layers = w.get("board_layers") or []

            row_data: dict[str, Any] = {
                "id": w.get("id"),
                "manufacturer": w.get("manufacturer"),
                "brand": w.get("brand"),
                "category": w.get("category"),
                "series": w.get("series"),
                "name_en": w.get("name_en"),
                "name_ja": w.get("name_ja"),
                "wall_type": w.get("wall_type"),
                "total_thickness_mm": w.get("total_thickness_mm"),
                "weight_kg_m2_approx": w.get("weight_kg_m2_approx"),
                "face_layers": format_face_layers_summary(board_layers),
                "board_alternative": w.get("board_alternative"),
                "insulation": format_insulation_summary(ins),
                "insulation_material": ins.get("material") if isinstance(ins, dict) else None,
                "insulation_density_kg_m3": ins.get("density_kg_m3") if isinstance(ins, dict) else None,
                "insulation_thickness_mm": ins.get("thickness_mm") if isinstance(ins, dict) else None,
                "insulation_layers": ins.get("layers") if isinstance(ins, dict) else None,
                "adhesive": w.get("adhesive"),
                "joint": w.get("joint"),
                "stud": framing.get("stud"),
                "runner": framing.get("runner"),
                "stud_spacing_mm": str(framing.get("spacing_mm")) if framing.get("spacing_mm") is not None else None,
                "stud_arrangement": framing.get("arrangement"),
                "spacer": framing.get("spacer"),
                "batten": framing.get("batten"),
                "fire_resistance": w.get("fire_resistance"),
                "fire_certification": w.get("fire_certification"),
                "sound_insulation_TLD": w.get("sound_insulation_TLD"),
                "sound_certification": w.get("sound_certification"),
                "sound_metric_note": w.get("sound_metric_note"),
                "u_value_W_m2K": w.get("u_value_W_m2K"),
                "u_value_source": w.get("u_value_source"),
                "use_cases": w.get("use_cases"),
                "catalog_page": w.get("catalog_page"),
                "catalog_id": catalog_id,
                "source_url": source_url,
                "source_file": source_name,
                "source_name": src_cat.get("title_en") or metadata.get("dataset") or source_name,
                "source_publication_date": pub_date,
                "source_access_date": today_str,
                "evidence_type": "MANUFACTURER_CATALOG",
                "verification_status": "PARTIALLY_VERIFIED",
                "confidence_level": "HIGH",
                "confidence_score": 0.95,
                "data_quality_flag": (
                    "INDICATIVE_U_VALUE"
                    if "calculated" in str(w.get("u_value_source") or "").lower()
                    else "CATALOG_VERIFIED"
                ),
                "training_eligible": 1 if w.get("u_value_W_m2K") is not None else 0,
            }

            embed_text = build_wall_text_for_embedding(row_data)
            res = self.storage.save_wall_with_chunks(
                row_data=row_data,
                chunks=[embed_text],
                board_layers=board_layers,
                raw_markdown=embed_text,
            )
            walls_imported += 1
            chunks_total += res["chunks_indexed"]

        return {
            "materials_indexed": materials_indexed,
            "imported_walls": walls_imported,
            "chunks_indexed": chunks_total,
            "source_file": source_name,
        }
