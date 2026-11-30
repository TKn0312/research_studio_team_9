"""
SpecSynth AI — EPD PDF inventory, text extraction and review-template workflow.

This tool does NOT automatically certify, harmonise or populate EPD impact values.
It extracts searchable text as a review aid and creates a blank, traceable review
template. All environmental numbers must be manually checked against the PDF.
"""
from __future__ import annotations
import argparse
import csv
import json
import re
import sys
from datetime import datetime, timezone
from pathlib import Path

try:
    import fitz  # PyMuPDF
except ImportError:
    fitz = None

REGISTRATION_RE = re.compile(r"EPD-IES-\d{7}:\d{3}", re.I)

def read_candidate_register(dataset_root: Path) -> list[dict]:
    candidates = [
        dataset_root / "02_Datasets" / "02_EPD_Environmental" / "01_Registry_Candidates" / "epd_registry_source_register.csv",
        dataset_root / "02_Datasets" / "Environmental" / "epd_candidate_products.csv",
    ]
    for path in candidates:
        if path.exists():
            with path.open("r", encoding="utf-8-sig", newline="") as f:
                return list(csv.DictReader(f))
    raise FileNotFoundError("No EPD candidate register found. Expected the new source register or existing epd_candidate_products.csv.")

def workflow_dirs(root: Path) -> dict[str, Path]:
    base = root / "02_Datasets" / "02_EPD_Environmental"
    return {
        "pdf": base / "02_EPD_PDFs",
        "text": base / "03_Raw_Text_Extraction",
        "review": base / "04_Reviewed_Environmental_Data",
        "validation": root / "06_ML" / "03_Validation" / "EPD_Workflow",
    }

def extract_pdfs(dataset_root: Path) -> dict:
    if fitz is None:
        raise RuntimeError("PyMuPDF is missing. Install it with: pip install -r requirements.txt")
    dirs = workflow_dirs(dataset_root)
    for p in dirs.values():
        p.mkdir(parents=True, exist_ok=True)
    pdfs = sorted(dirs["pdf"].glob("*.pdf"))
    results = []
    for pdf in pdfs:
        doc = fitz.open(pdf)
        page_texts = []
        for page_no, page in enumerate(doc, start=1):
            page_texts.append(f"\\n\\n===== PDF PAGE {page_no} =====\\n" + page.get_text("text"))
        raw = "".join(page_texts)
        out = dirs["text"] / (pdf.stem + ".txt")
        out.write_text(raw, encoding="utf-8")
        ids = sorted(set(REGISTRATION_RE.findall(raw)))
        results.append({
            "pdf_filename": pdf.name,
            "pages": len(doc),
            "registration_numbers_found": ids,
            "text_file": str(out),
            "manual_pdf_identity_check_required": True,
        })
        doc.close()
    return {
        "generated_utc": datetime.now(timezone.utc).isoformat(),
        "pdf_count": len(pdfs),
        "pdfs": results,
        "notice": "Raw text extraction only. Tables and values require manual PDF-page verification.",
    }

def ensure_review_template(dataset_root: Path, candidates: list[dict]) -> Path:
    review_dir = workflow_dirs(dataset_root)["review"]
    review_dir.mkdir(parents=True, exist_ok=True)
    path = review_dir / "epd_extraction_review_template.csv"
    if path.exists():
        return path  # Never overwrite a user's reviewed work.
    fields = [
        "registration_number","epd_version","product_name","epd_owner","geographical_scope",
        "publication_date","valid_until","pcr_and_version","declared_or_functional_unit",
        "reference_product_or_thickness","impact_indicator","indicator_unit","lifecycle_module",
        "value","pdf_filename","pdf_page","extraction_method","review_status","reviewer_notes"
    ]
    with path.open("w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=fields)
        writer.writeheader()
        for c in candidates:
            reg = c.get("registration_number", "")
            if not reg:
                continue
            writer.writerow({
                "registration_number": reg,
                "epd_version": reg.split(":")[-1] if ":" in reg else "",
                "product_name": c.get("epd_name", ""),
                "epd_owner": c.get("owner", ""),
                "geographical_scope": c.get("geographical_scope", ""),
                "valid_until": c.get("validity_date", ""),
                "pdf_filename": "",
                "pdf_page": "",
                "extraction_method": "manual_from_original_pdf",
                "review_status": "PENDING",
                "value": "",
            })
    return path

def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--dataset-root", required=True, help="Absolute path to SpecSynth_AI/04_Product_Dataset")
    args = parser.parse_args()
    root = Path(args.dataset_root).expanduser().resolve()
    if not root.exists():
        print(f"Dataset root does not exist: {root}", file=sys.stderr)
        return 2
    candidates = read_candidate_register(root)
    template = ensure_review_template(root, candidates)
    result = extract_pdfs(root) if any(workflow_dirs(root)["pdf"].glob("*.pdf")) else {
        "pdf_count": 0, "pdfs": [],
        "notice": "No PDFs found. Download original PDFs into 02_Datasets/02_EPD_Environmental/02_EPD_PDFs and rerun."
    }
    result["candidate_count"] = len(candidates)
    result["review_template"] = str(template)
    out = workflow_dirs(root)["validation"] / "epd_pdf_inventory_report.json"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(result, indent=2, ensure_ascii=False))
    print(f"\\nReport saved: {out}")
    print(f"Review template: {template}")
    return 0

if __name__ == "__main__":
    raise SystemExit(main())
