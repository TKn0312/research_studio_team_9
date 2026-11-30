#!/usr/bin/env python3
"""Validate the SpecSynth AI EPD source partition without promoting it to the main catalogue."""
import argparse, json
from pathlib import Path
import pandas as pd

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dataset-root", required=True, help="Path to 02_EPD_Environmental")
    args = ap.parse_args()
    root = Path(args.dataset_root)
    products = pd.read_csv(root/"01_Source_Extracted/epd_product_register_v1.2.csv")
    gwp = pd.read_csv(root/"01_Source_Extracted/epd_gwp_total_by_module_v1.2.csv")
    mapping = pd.read_csv(root/"02_Product_Mapping/epd_to_catalogue_mapping_v1.2.csv")
    variants = pd.read_csv(root/"02_Product_Mapping/epd_reference_variants_v1.2.csv")
    rules = pd.read_csv(root/"03_Normalisation/epd_normalisation_rules_v1.2.csv")
    required_modules = {"A1-A3","A4","A5","B1-B7","C1","C2","C3","C4","D"}
    errors, warnings = [], []
    if products.epd_product_id.nunique() != 7 or len(products) != 7:
        errors.append("Expected exactly 7 unique EPD product records.")
    if len(gwp) != 63 or gwp.groupby("epd_product_id").size().ne(9).any():
        errors.append("Expected 9 GWP-total lifecycle-module rows per EPD product (63 total).")
    for pid, group in gwp.groupby("epd_product_id"):
        if set(group.lifecycle_module) != required_modules:
            errors.append(f"{pid}: lifecycle module set incomplete or duplicated.")
    if gwp.duplicated(["epd_product_id","indicator","lifecycle_module"]).any():
        errors.append("Duplicate EPD indicator/module rows.")
    if not set(gwp.epd_product_id).issubset(set(products.epd_product_id)):
        errors.append("GWP rows reference unknown EPD product IDs.")
    if mapping.epd_product_id.nunique() != 7:
        errors.append("Mapping file must contain one row per EPD product.")
    if mapping.main_catalogue_product_id.notna().any() or mapping.main_catalogue_variant_id.notna().any():
        warnings.append("Catalogue mapping contains IDs; human evidence review is required before accepting.")
    if gwp.pdf_visual_verification.fillna("PENDING").ne("VERIFIED").any():
        warnings.append("At least one GWP value has not completed page-by-page visual sign-off.")
    if mapping.mapping_decision.ne("MATCHED_EXACT").any():
        warnings.append("One or more EPD products remain outside the main catalogue pending exact identity evidence.")
    if rules.approved_for_release.astype(str).str.lower().eq("true").any():
        warnings.append("A normalisation rule is marked approved; verify its evidence and sign-off.")
    report = {
      "dataset":"SpecSynth AI EPD Environmental Source Dataset",
      "status":"FAIL" if errors else ("PASS_WITH_WARNINGS" if warnings else "PASS"),
      "products":int(len(products)),
      "gwp_total_records":int(len(gwp)),
      "reference_variants":int(len(variants)),
      "synthetic_records":0,
      "exact_main_catalogue_matches":int(mapping.mapping_decision.eq("MATCHED_EXACT").sum()),
      "errors":errors,"warnings":warnings,
      "important":"Structural validation is not proof of transcription correctness, product equivalence, or EPD comparability. Do not release to production/ML until PDF QA, mapping, and normalisation approvals are complete."
    }
    out = root/"05_Validated_Release/epd_dataset_validation_report_v1.2.json"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report, indent=2))
    raise SystemExit(1 if errors else 0)
if __name__ == "__main__":
    main()
