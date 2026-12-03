import os
import re
import json
import time
import tempfile
from datetime import date
from pathlib import Path
from typing import Any, BinaryIO, Literal, Optional, Union

import requests
from pydantic import BaseModel, Field
from docling.document_converter import DocumentConverter, PdfFormatOption
from docling.datamodel.base_models import InputFormat
from docling.datamodel.pipeline_options import PdfPipelineOptions

from staging_store import StagingStore


SWATCHES_DEFAULT_DIR = "extracted_swatches"
_MODELS_CACHE: dict[str, list[str]] = {}
_CONVERTER_CACHE: dict[bool, DocumentConverter] = {}


# ==========================================
# 1. Category-First Classification & Schemas
# ==========================================
SupportedCategory = Literal[
    "Wall Assembly",
    "Thermal Insulation / Board",
    "Plumbing Fixture",
    "Door / Window",
    "Lighting / Electrical",
    "Structural Material",
    "Needs Review",
]


class DocumentCategoryClassification(BaseModel):
    category: SupportedCategory = Field(
        description="Primary construction product category of the document. Use 'Needs Review' if uncertain."
    )
    product_type: str = Field(description="Specific product type, e.g., 'Single-handle lavatory faucet', 'Gypsum partition wall', 'PIR insulation board'.")
    category_confidence: float = Field(description="Confidence from 0.0 to 1.0 in the category classification.")
    reasoning: str = Field(description="Brief reason for choosing this category.")


class WallAssemblyAttributes(BaseModel):
    total_thickness_mm: Optional[float] = None
    weight_kg_m2: Optional[float] = None
    u_value_W_m2K: Optional[float] = None
    fire_resistance: Optional[str] = None
    sound_insulation_TLD: Optional[float] = None
    acoustic_rating: Optional[str] = None
    framing: Optional[str] = None
    insulation: Optional[str] = None
    face_layers: Optional[str] = None
    use_cases: Optional[str] = None


class PlumbingFixtureAttributes(BaseModel):
    fixture_type: Optional[str] = Field(default=None, description="e.g., Single-handle lavatory faucet, undercounter sink, water closet")
    mounting_type: Optional[str] = Field(default=None, description="e.g., Deck-mount, wall-mount, undercounter")
    flow_rate_gpm: Optional[str] = Field(default=None, description="Flow rate in GPM / LPM")
    valve_cartridge_type: Optional[str] = Field(default=None, description="e.g., Ceramic disc cartridge")
    connection_size: Optional[str] = Field(default=None, description="Supply connection size, e.g., 3/8 in compression")
    dimensions: Optional[str] = Field(default=None, description="Overall spout height, reach, or basin dimensions")
    material: Optional[str] = Field(default=None, description="e.g., Brass, Vitreous china")
    finish_color: Optional[str] = Field(default=None, description="e.g., Polished Chrome, Brushed Nickel")
    certifications: Optional[str] = Field(default=None, description="e.g., WaterSense, ADA, ASME A112.18.1, NSF/ANSI 61")


class InsulationProductAttributes(BaseModel):
    material_family: Optional[str] = None
    thickness_mm: Optional[float] = None
    thermal_conductivity_W_mK: Optional[float] = None
    conductivity_scope: Optional[str] = Field(default=None, description="e.g., lambda_D or lambda_B")
    density_kg_m3: Optional[float] = None
    compressive_strength_kPa: Optional[float] = None
    reaction_to_fire: Optional[str] = None
    application: Optional[str] = None


class GenericProductAttributes(BaseModel):
    dimensions: Optional[str] = None
    material: Optional[str] = None
    finish_color: Optional[str] = None
    performance_summary: Optional[str] = None
    certifications: Optional[str] = None
    installation_method: Optional[str] = None
    application: Optional[str] = None


class GenericProductIntake(BaseModel):
    product_name: str = Field(description="Commercial product name")
    manufacturer: Optional[str] = Field(default=None, description="Manufacturer or brand name")
    model_number: Optional[str] = Field(default=None, description="Catalog / model / SKU number")
    source_citation: Optional[str] = Field(default=None, description="Page number or section title")
    extraction_confidence: Optional[float] = Field(default=None, description="0.0 to 1.0")
    confidence_reasoning: Optional[str] = Field(default=None)
    attributes: dict[str, Any] = Field(default_factory=dict)


# ==========================================
# 2. Gemini Model Cascade
# ==========================================
def get_available_models(api_key: str) -> list[str]:
    cache_key = api_key[-8:] if api_key else "default"
    if cache_key in _MODELS_CACHE:
        return _MODELS_CACHE[cache_key]

    url = f"https://generativelanguage.googleapis.com/v1beta/models?key={api_key}"
    try:
        res = requests.get(url, timeout=8)
        if res.status_code == 200:
            valid = []
            for m in res.json().get("models", []):
                name = m.get("name", "").replace("models/", "")
                methods = m.get("supportedGenerationMethods", [])
                if "generateContent" in methods and not any(
                    bad in name.lower()
                    for bad in ["tts", "audio", "embed", "imagen", "vision", "aqa", "bisect", "thinking", "exp", "gemma", "learnlm"]
                ):
                    valid.append(name)
            if valid:
                _MODELS_CACHE[cache_key] = valid
                return valid
    except Exception:
        pass
    return ["gemini-2.0-flash", "gemini-2.5-flash", "gemini-1.5-flash", "gemini-1.5-pro"]


def _call_gemini_json(prompt: str, api_key: str) -> str:
    discovered = get_available_models(api_key)
    priority = ["gemini-2.0-flash", "gemini-2.5-flash", "gemini-1.5-flash", "gemini-1.5-flash-latest", "gemini-1.5-pro"]
    cascade = [m for m in priority if m in discovered] + [m for m in discovered if m not in priority]

    payload = {
        "contents": [{"parts": [{"text": prompt}]}],
        "generationConfig": {"responseMimeType": "application/json", "temperature": 0.0},
    }
    headers = {"Content-Type": "application/json", "Connection": "close"}

    last_err: Optional[Exception] = None
    for model_name in cascade[:5]:
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{model_name}:generateContent?key={api_key}"
        for _ in range(2):
            try:
                with requests.Session() as sess:
                    res = sess.post(url, headers=headers, json=payload, timeout=(8, 25))
                if res.status_code == 200:
                    raw = res.json()["candidates"][0]["content"]["parts"][0]["text"].strip()
                    if raw.startswith("```json"):
                        raw = raw.split("```json")[1].split("```")[0].strip()
                    elif raw.startswith("```"):
                        raw = raw.split("```")[1].split("```")[0].strip()
                    return raw
                elif res.status_code == 503:
                    last_err = Exception(f"HTTP 503 ({model_name})")
                    time.sleep(1)
                    continue
                elif res.status_code == 429:
                    last_err = Exception(f"HTTP 429 ({model_name})")
                    break
                else:
                    last_err = Exception(f"HTTP {res.status_code} ({model_name}): {res.text[:200]}")
                    break
            except Exception as err:
                last_err = err
                break
    if last_err:
        raise last_err
    raise RuntimeError("No Gemini models available.")


# ==========================================
# 3. Category-First Extraction Logic
# ==========================================
def classify_document_category(markdown_text: str, source_name: str, api_key: str) -> DocumentCategoryClassification:
    schema_json = json.dumps(DocumentCategoryClassification.model_json_schema(), indent=2)
    prompt = f"""
    Classify this construction product specification document ({source_name}) into its true product category.
    Return ONLY valid JSON matching:
    {schema_json}

    Rules:
    - Do NOT default to 'Wall Assembly' unless the document actually describes a wall/partition system.
    - Faucets, sinks, toilets, showers, valves -> 'Plumbing Fixture'.
    - Insulation boards, batts, mineral wool, PIR, EPS -> 'Thermal Insulation / Board'.
    - If genuinely ambiguous, use 'Needs Review'.

    DOCUMENT EXCERPT:
    {markdown_text[:3500]}
    """
    raw = _call_gemini_json(prompt, api_key)
    cls = DocumentCategoryClassification.model_validate_json(raw)
    if cls.category_confidence < 0.5:
        cls.category = "Needs Review"
    return cls


def extract_product_by_category(
    markdown_text: str,
    source_name: str,
    api_key: str,
) -> dict[str, Any]:
    cls = classify_document_category(markdown_text, source_name, api_key)

    attr_model_map = {
        "Wall Assembly": WallAssemblyAttributes,
        "Plumbing Fixture": PlumbingFixtureAttributes,
        "Thermal Insulation / Board": InsulationProductAttributes,
    }
    attr_model = attr_model_map.get(cls.category, GenericProductAttributes)
    attr_schema = json.dumps(attr_model.model_json_schema(), indent=2)
    intake_schema = json.dumps(GenericProductIntake.model_json_schema(), indent=2)

    prompt = f"""
    Extract structured product specifications from this {cls.category} document ({source_name}).
    Return ONLY a valid JSON object matching this envelope schema:
    {intake_schema}

    And populate `attributes` strictly matching this category-specific schema:
    {attr_schema}

    Rules:
    - Do NOT invent or guess missing values; use null if not stated in the document.
    - Never force non-wall products into wall attributes.

    DOCUMENT TEXT:
    {markdown_text[:7000]}
    """
    raw = _call_gemini_json(prompt, api_key)
    parsed = GenericProductIntake.model_validate_json(raw)
    validated_attrs = attr_model.model_validate(parsed.attributes or {}).model_dump()

    return {
        "product_name": parsed.product_name,
        "manufacturer": parsed.manufacturer,
        "model_number": parsed.model_number,
        "category": cls.category,
        "product_type": cls.product_type,
        "category_confidence": cls.category_confidence,
        "extraction_confidence": parsed.extraction_confidence,
        "source_citation": parsed.source_citation,
        "attributes": validated_attrs,
    }


# ==========================================
# 4. Docling PDF Parser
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

        if extract_images:
            if True not in _CONVERTER_CACHE:
                opts = PdfPipelineOptions()
                opts.generate_picture_images = True
                opts.generate_page_images = False
                _CONVERTER_CACHE[True] = DocumentConverter(
                    format_options={InputFormat.PDF: PdfFormatOption(pipeline_options=opts)}
                )
            conv_result = _CONVERTER_CACHE[True].convert(pdf_path)
        else:
            if False not in _CONVERTER_CACHE:
                _CONVERTER_CACHE[False] = DocumentConverter()
            conv_result = _CONVERTER_CACHE[False].convert(pdf_path)

        md_text = conv_result.document.export_to_markdown()
        return {"markdown": md_text}
    finally:
        if temp_pdf_path and os.path.exists(temp_pdf_path):
            try:
                os.remove(temp_pdf_path)
            except OSError:
                pass


# ==========================================
# 5. Category-Agnostic SpecIndexer
# ==========================================
class SpecIndexer:
    def __init__(
        self,
        storage: Optional[StagingStore] = None,
        api_key: Optional[str] = None,
    ):
        self.api_key = api_key or os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY")
        self.storage = storage or StagingStore(api_key=self.api_key)

    def ingest_pdf(
        self,
        pdf_source: Union[str, Path, bytes, BinaryIO],
        source_name: str,
        api_key: Optional[str] = None,
        extract_images: bool = False,
    ) -> dict[str, Any]:
        active_key = api_key or self.api_key
        if not active_key:
            raise ValueError("Google AI Studio API Key is required for PDF extraction.")

        parsed = parse_pdf_with_docling(pdf_source, source_name, extract_images=extract_images)
        extracted = extract_product_by_category(parsed["markdown"], source_name, active_key)

        saved = self.storage.upsert_staged_product(
            product_name=extracted["product_name"],
            manufacturer=extracted["manufacturer"],
            model_number=extracted["model_number"],
            category=extracted["category"],
            product_type=extracted["product_type"],
            attributes=extracted["attributes"],
            source_file=source_name,
            source_citation=extracted["source_citation"],
            source_access_date=date.today().isoformat(),
            extraction_confidence=extracted["extraction_confidence"],
            category_confidence=extracted["category_confidence"],
            raw_markdown=parsed["markdown"],
        )
        return saved
