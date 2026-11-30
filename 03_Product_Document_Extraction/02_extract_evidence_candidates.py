#!/usr/bin/env python
"""
SpecSynth AI — Evidence Candidate Extraction
Extracts page-level text from a manufacturer PDF and identifies candidate
technical values with traceable page/snippet references.

This is an extraction aid only. It does NOT verify manufacturer claims.
Requires the existing PyMuPDF installation: pip install PyMuPDF
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

try:
    import fitz  # PyMuPDF
except ImportError:
    print(
        "ERROR: PyMuPDF is not installed in this Python environment.\n"
        "Activate the existing SpecSynth extraction environment and install "
        "PyMuPDF only if it is genuinely missing.",
        file=sys.stderr,
    )
    raise SystemExit(2)


PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    (
        "thermal_conductivity",
        re.compile(
            r"(?i)(?:thermal\s+conductivity|declared\s+thermal\s+conductivity|"
            r"conductivity|lambda|λ)\s*[:=]?\s*"
            r"(?P<value>\d+(?:[.,]\d+)?)\s*"
            r"(?P<unit>W\s*/\s*m\s*[·.]?\s*K|W\s*/\s*\(?m\s*[·.]?\s*K\)?)"
        ),
    ),
    (
        "product_thickness",
        re.compile(
            r"(?i)(?:thickness|厚さ)\s*[:=]?\s*"
            r"(?P<value>\d+(?:[.,]\d+)?)\s*(?P<unit>mm|cm)"
        ),
    ),
    (
        "compressive_strength",
        re.compile(
            r"(?i)(?:compressive\s+strength|compressive\s+stress)\s*"
            r"[:=]?\s*(?P<value>\d+(?:[.,]\d+)?)\s*"
            r"(?P<unit>kPa|MPa)"
        ),
    ),
    (
        "reaction_to_fire",
        re.compile(
            r"(?i)(?:reaction\s+to\s+fire|fire\s+classification|euroclass)"
            r"\s*[:=]?\s*(?P<value>A1|A2(?:-s[0-3],d[0-2])?|"
            r"B(?:-s[0-3],d[0-2])?|C(?:-s[0-3],d[0-2])?|"
            r"D(?:-s[0-3],d[0-2])?|E|F)"
        ),
    ),
    (
        "density",
        re.compile(
            r"(?i)(?:density|bulk\s+density)\s*[:=]?\s*"
            r"(?P<value>\d+(?:[.,]\d+)?)\s*"
            r"(?P<unit>kg\s*/\s*m(?:³|3))"
        ),
    ),
    (
        "global_warming_potential",
        re.compile(
            r"(?i)(?:GWP|global\s+warming\s+potential)\s*"
            r"[:=]?\s*(?P<value>-?\d+(?:[.,]\d+)?)\s*"
            r"(?P<unit>kg\s*CO2(?:e|eq)?\s*/\s*"
            r"(?:m²|m2|kg|declared\s+unit))?"
        ),
    ),
]


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def parse_number(raw: str) -> float | None:
    try:
        # Decimal comma is accepted only when there is no decimal point.
        normalized = raw.replace(",", ".") if "," in raw and "." not in raw else raw
        return float(normalized)
    except (TypeError, ValueError):
        return None


def extract_candidates(page_number: int, page_text: str) -> list[dict[str, Any]]:
    candidates: list[dict[str, Any]] = []
    for property_name, pattern in PATTERNS:
        for match in pattern.finditer(page_text):
            start = max(0, match.start() - 140)
            end = min(len(page_text), match.end() + 140)
            raw_value = match.groupdict().get("value")
            raw_unit = match.groupdict().get("unit")
            candidates.append(
                {
                    "candidate_id": f"P{page_number:04d}-{property_name}-{len(candidates)+1:03d}",
                    "property_key": property_name,
                    "raw_value": raw_value,
                    "parsed_numeric_value": parse_number(raw_value) if raw_value else None,
                    "raw_unit": raw_unit.strip() if raw_unit else None,
                    "source_page": page_number,
                    "source_snippet": re.sub(r"\s+", " ", page_text[start:end]).strip(),
                    "extraction_method": "regex_candidate",
                    "review_status": "unreviewed",
                    "reviewer": None,
                    "review_notes": None,
                }
            )
    return candidates


def main() -> int:
    parser = argparse.ArgumentParser(
        description="Extract page-referenced technical property candidates from a PDF."
    )
    parser.add_argument("--pdf", required=True, help="Input manufacturer PDF.")
    parser.add_argument("--evidence-id", required=True, help="Evidence ID used in the registry.")
    parser.add_argument("--product-id", required=True, help="Unified product ID linked to this evidence.")
    parser.add_argument("--manufacturer", required=True, help="Manufacturer name as recorded in the product dataset.")
    parser.add_argument("--document-type", default="technical_datasheet",
                        choices=["technical_datasheet", "epd", "certificate",
                                 "manufacturer_document", "test_report", "other"])
    parser.add_argument("--output", help="Output JSON path. Defaults beside the PDF.")
    args = parser.parse_args()

    pdf_path = Path(args.pdf).expanduser().resolve()
    if not pdf_path.is_file():
        print(f"ERROR: PDF not found: {pdf_path}", file=sys.stderr)
        return 2
    if pdf_path.suffix.lower() != ".pdf":
        print("ERROR: Input file must have a .pdf extension.", file=sys.stderr)
        return 2

    output_path = (
        Path(args.output).expanduser().resolve()
        if args.output
        else pdf_path.with_name(f"{pdf_path.stem}_evidence_extraction.json")
    )

    page_records: list[dict[str, Any]] = []
    all_candidates: list[dict[str, Any]] = []
    pages_without_text: list[int] = []

    try:
        with fitz.open(pdf_path) as pdf:
            page_count = pdf.page_count
            for index, page in enumerate(pdf, start=1):
                text = page.get_text("text") or ""
                if not text.strip():
                    pages_without_text.append(index)
                candidates = extract_candidates(index, text)
                all_candidates.extend(candidates)
                page_records.append(
                    {
                        "page_number": index,
                        "text_character_count": len(text),
                        "candidate_count": len(candidates),
                        "has_extractable_text": bool(text.strip()),
                    }
                )
    except Exception as exc:
        print(f"ERROR: Could not read PDF: {exc}", file=sys.stderr)
        return 3

    property_keys = sorted({c["property_key"] for c in all_candidates})
    result = {
        "extraction_metadata": {
            "format_version": "1.0.0",
            "created_at_utc": datetime.now(timezone.utc).isoformat(),
            "evidence_id": args.evidence_id,
            "product_id": args.product_id,
            "manufacturer": args.manufacturer,
            "document_type": args.document_type,
            "source_filename": pdf_path.name,
            "source_absolute_path": str(pdf_path),
            "source_sha256": sha256_file(pdf_path),
            "page_count": page_count,
            "extraction_engine": f"PyMuPDF {getattr(fitz, 'VersionBind', 'unknown')}",
            "extraction_status": "completed",
            "verification_status": "unreviewed",
            "important_notice": (
                "Extracted values are candidates only. Confirm each value against "
                "the cited page and the manufacturer's document before marking verified."
            ),
        },
        "page_index": page_records,
        "candidate_properties": all_candidates,
        "summary": {
            "candidate_count": len(all_candidates),
            "properties_found": property_keys,
            "pages_without_extractable_text": pages_without_text,
            "ocr_required_for_pages": pages_without_text,
        },
    }

    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n",
                           encoding="utf-8")

    print("SpecSynth evidence extraction completed.")
    print(f"PDF: {pdf_path.name}")
    print(f"Pages: {page_count}")
    print(f"Candidate properties: {len(all_candidates)}")
    print(f"Pages with no extractable text (OCR review): {len(pages_without_text)}")
    print(f"Output: {output_path}")
    print("Verification status: UNREVIEWED — no product verification was changed.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
