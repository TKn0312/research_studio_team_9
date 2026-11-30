"""Structural validator for manually reviewed EPD rows. Does not judge comparability."""
import argparse, csv, json, math
from pathlib import Path
from datetime import datetime, timezone

REQUIRED = [
    "registration_number","product_name","declared_or_functional_unit",
    "impact_indicator","indicator_unit","lifecycle_module","value",
    "pdf_filename","pdf_page","review_status"
]
ALLOWED_MODULES = {"A1-A3","A1","A2","A3","A4","A5","B1","B2","B3","B4","B5","B6","B7",
                   "C1","C2","C3","C4","D","A1-A3+A4+A5","A1-A5","C1-C4"}

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("--dataset-root",required=True)
    args=ap.parse_args()
    root=Path(args.dataset_root).resolve()
    csv_path=root/"02_Datasets/02_EPD_Environmental/04_Reviewed_Environmental_Data/epd_extraction_review_template.csv"
    if not csv_path.exists():
        raise FileNotFoundError(csv_path)
    with csv_path.open(encoding="utf-8-sig",newline="") as f:
        rows=list(csv.DictReader(f))
    errors=[]; warnings=[]
    for i,row in enumerate(rows,start=2):
        for col in REQUIRED:
            if not row.get(col,"").strip():
                errors.append(f"Row {i}: missing {col}")
        if row.get("review_status","").strip().upper() not in {"REVIEWED","REJECTED"}:
            warnings.append(f"Row {i}: review_status is not REVIEWED/REJECTED")
        val=row.get("value","").strip()
        if val:
            try:
                x=float(val)
                if not math.isfinite(x): raise ValueError()
            except ValueError:
                errors.append(f"Row {i}: value must be a finite number")
        module=row.get("lifecycle_module","").strip()
        if module and module not in ALLOWED_MODULES:
            warnings.append(f"Row {i}: unfamiliar module label '{module}' — retain original EPD label and review manually")
        page=row.get("pdf_page","").strip()
        if page:
            try:
                if int(page)<1: raise ValueError()
            except ValueError:
                errors.append(f"Row {i}: pdf_page must be a positive integer")
    report={"generated_utc":datetime.now(timezone.utc).isoformat(),"rows":len(rows),
            "errors":errors,"warnings":warnings,
            "status":"PASS" if not errors else "FAIL",
            "scope_note":"Structural checks only; not an EPD comparability, validity or independent accuracy assessment."}
    out=root/"06_ML/03_Validation/EPD_Workflow/epd_review_validation_report.json"
    out.parent.mkdir(parents=True,exist_ok=True)
    out.write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2)); print(f"Report saved: {out}")
    return 0 if not errors else 1

if __name__=="__main__":
    raise SystemExit(main())
