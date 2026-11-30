#!/usr/bin/env python
"""
SpecSynth AI — EPD source-data validation.
Run from any folder:
python validate_epd_dataset.py --dataset-root "...\04_Product_Dataset\02_Datasets\02_EPD_Environmental"
This validates structure and internal consistency. It does NOT prove PDF correctness.
"""
from pathlib import Path
import argparse, json
import pandas as pd

EXPECTED_MODULES = ["A1-A3","A4","A5","B1-B7","C1","C2","C3","C4","D"]

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dataset-root", required=True)
    ap.add_argument("--require-pdf-qa", action="store_true",
                    help="Fail unless every review row is marked VERIFIED and signed.")
    ap.add_argument("--require-mapping", action="store_true",
                    help="Fail unless every EPD has an approved catalogue mapping.")
    args = ap.parse_args()
    root = Path(args.dataset_root)
    source = root/"01_Source_Extracted"
    mapping = root/"02_Product_Mapping"/"epd_to_catalogue_mapping_template.csv"
    qa = root/"04_QA_Review"/"epd_manual_pdf_review_template.csv"
    products_file = source/"epd_product_register_v1.1.csv"
    impacts_file = source/"epd_gwp_total_by_module_v1.1.csv"

    errors, warnings = [], []
    for f in [products_file, impacts_file, mapping, qa]:
        if not f.exists(): errors.append(f"Missing required file: {f}")

    if errors:
        print(json.dumps({"status":"FAIL","errors":errors},indent=2)); raise SystemExit(1)

    products = pd.read_csv(products_file)
    impacts = pd.read_csv(impacts_file)
    map_df = pd.read_csv(mapping).fillna("")
    qa_df = pd.read_csv(qa).fillna("")

    if products.epd_product_id.duplicated().any(): errors.append("Duplicate EPD product IDs.")
    if impacts.duplicated(["epd_product_id","indicator","lifecycle_module"]).any():
        errors.append("Duplicate product/indicator/module records.")
    if len(products) != 7: warnings.append(f"Expected 7 products; found {len(products)}.")
    if len(impacts) != len(products)*9: errors.append("Expected exactly 9 GWP-total modules per EPD product.")
    for pid in products.epd_product_id:
        got=set(impacts.loc[impacts.epd_product_id==pid,"lifecycle_module"])
        if got != set(EXPECTED_MODULES):
            errors.append(f"{pid}: lifecycle module set mismatch: {sorted(got)}")
    if impacts.declared_value.isna().any(): errors.append("Null GWP-total values found.")
    if not (impacts.indicator=="GWP-total").all(): errors.append("Unexpected indicator in GWP file.")
    if not (impacts.indicator_unit=="kg CO2 eq.").all(): errors.append("Unexpected indicator unit.")
    if impacts.pdf_visual_verification.ne("VERIFIED").any():
        warnings.append("At least one environmental value has not been visually verified against the original PDF.")
    if args.require_pdf_qa:
        incomplete=qa_df[(qa_df.pdf_visual_check!="VERIFIED") | (qa_df.reviewer=="") | (qa_df.review_date=="")]
        if len(incomplete): errors.append(f"{len(incomplete)} PDF QA checks remain unsigned/unverified.")
    if args.require_mapping:
        incomplete=map_df[(map_df.mapping_decision!="APPROVED") | (map_df.catalogue_product_id=="")]
        if len(incomplete): errors.append(f"{len(incomplete)} product-to-catalogue mappings remain unapproved.")
    if map_df.epd_product_id.duplicated().any(): errors.append("Duplicate EPD IDs in mapping file.")
    if products.epd_product_id.nunique()!=map_df.epd_product_id.nunique():
        warnings.append("Product register and mapping template do not have matching product counts.")

    report={
      "dataset":"SpecSynth AI EPD Environmental Source Dataset",
      "status":"FAIL" if errors else ("PASS_WITH_WARNINGS" if warnings else "PASS"),
      "products":int(len(products)),"gwp_total_records":int(len(impacts)),
      "synthetic_records":0,
      "pdf_visual_qa_complete":bool((impacts.pdf_visual_verification=="VERIFIED").all()),
      "mapping_complete":bool(((map_df.mapping_decision=="APPROVED") & (map_df.catalogue_product_id!="")).all()),
      "errors":errors,"warnings":warnings,
      "important":"A structural PASS is not proof of correct transcription or comparability."
    }
    out=root.parent.parent.parent/"06_ML"/"03_Validation"/"EPD_Workflow"/"epd_dataset_validation_report.json"
    out.parent.mkdir(parents=True,exist_ok=True)
    out.write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2))
    raise SystemExit(1 if errors else 0)

if __name__=="__main__": main()
