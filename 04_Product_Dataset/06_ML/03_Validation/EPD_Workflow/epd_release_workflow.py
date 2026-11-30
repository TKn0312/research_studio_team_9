#!/usr/bin/env python3
"""Gated EPD QA, validation and release workflow for SpecSynth AI."""
import argparse, csv, json, shutil, hashlib
from pathlib import Path
from datetime import datetime, timezone

def read_csv(p):
    with p.open("r",encoding="utf-8-sig",newline="") as f: return list(csv.DictReader(f))
def write_csv(p,rows,fields):
    p.parent.mkdir(parents=True,exist_ok=True)
    with p.open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.DictWriter(f,fieldnames=fields); w.writeheader(); w.writerows(rows)
def sha256(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for b in iter(lambda:f.read(1024*1024),b""): h.update(b)
    return h.hexdigest()
def paths(r):
    return {
      "products":r/"01_Source_Extracted/epd_product_register_v1.2.csv",
      "gwp":r/"01_Source_Extracted/epd_gwp_total_by_module_v1.2.csv",
      "variants":r/"02_Product_Mapping/epd_reference_variants_v1.2.csv",
      "mapping":r/"02_Product_Mapping/epd_to_catalogue_mapping_v1.2.csv",
      "rules":r/"03_Normalisation/epd_normalisation_rules_v1.2.csv",
      "qa":r/"04_QA_Review/epd_manual_pdf_review_v1.2.csv",
      "release":r/"05_Validated_Release"}
def prepare(r):
    p=paths(r); products=read_csv(p["products"])
    existing={x["epd_product_id"]:x for x in read_csv(p["qa"])} if p["qa"].exists() else {}
    rows=[]
    for prod in products:
        pid=prod.get("epd_product_id","")
        old=existing.get(pid,{})
        rows.append({
          "epd_product_id":pid,
          "pdf_filename":old.get("pdf_filename",prod.get("pdf_filename","")),
          "registration_version_check":old.get("registration_version_check","PENDING"),
          "product_identity_check":old.get("product_identity_check","PENDING"),
          "declared_unit_check":old.get("declared_unit_check","PENDING"),
          "gwp_module_values_check":old.get("gwp_module_values_check","PENDING"),
          "reference_thickness_R_check":old.get("reference_thickness_R_check","PENDING"),
          "scaling_rule_check":old.get("scaling_rule_check","PENDING"),
          "pdf_page_images_reviewed":old.get("pdf_page_images_reviewed","PENDING"),
          "reviewer":old.get("reviewer",""),"review_date":old.get("review_date",""),
          "qa_decision":old.get("qa_decision","NOT_RELEASED"),"notes":old.get("notes","")
        })
    write_csv(p["qa"],rows,list(rows[0].keys()))
    print(json.dumps({"qa_template":str(p["qa"]),"product_rows":len(rows),
      "instructions":"Review all seven PDFs. For each product, set each *_check and pdf_page_images_reviewed to PASS only after visual review; enter reviewer/date and set qa_decision=APPROVED only when all checks pass."},indent=2))
def validate(r):
    p=paths(r); errors=[]; warnings=[]
    for k in ("products","gwp","variants","mapping","rules","qa"):
        if not p[k].exists(): errors.append("Missing "+str(p[k]))
    if errors: print(json.dumps({"status":"BLOCKED","errors":errors},indent=2)); return 2
    products,gwp,variants,mapping,rules,qa=[read_csv(p[k]) for k in ("products","gwp","variants","mapping","rules","qa")]
    ids={x.get("epd_product_id") for x in products}
    if len(products)!=7 or len(ids)!=7: errors.append("Expected seven unique EPD products")
    if len(gwp)!=63: errors.append(f"Expected 63 GWP module rows; found {len(gwp)}")
    if len(variants)!=7: errors.append(f"Expected seven EPD reference variants; found {len(variants)}")
    if {x.get("epd_product_id") for x in qa}!=ids: errors.append("QA must contain exactly one row for each EPD product")
    checks=["registration_version_check","product_identity_check","declared_unit_check","gwp_module_values_check","reference_thickness_R_check","scaling_rule_check","pdf_page_images_reviewed"]
    qa_bad=[x for x in qa if x.get("qa_decision")!="APPROVED" or any(x.get(c)!="PASS" for c in checks) or not x.get("reviewer") or not x.get("review_date")]
    if qa_bad: warnings.append(f"{len(qa_bad)} of 7 product-level PDF reviews are not fully approved")
    map_bad=[x for x in mapping if x.get("review_status")!="APPROVED"]
    if map_bad: warnings.append(f"{len(map_bad)} catalogue identity decisions lack human sign-off")
    rule_bad=[x for x in rules if x.get("approval_status") not in ("APPROVED","NOT_APPLICABLE") or x.get("approved_for_release") not in ("True","NOT_APPLICABLE")]
    if rule_bad: warnings.append(f"{len(rule_bad)} normalisation decisions are not approved or marked NOT_APPLICABLE")
    report={"dataset":"SpecSynth AI EPD Environmental Source Dataset","generated_utc":datetime.now(timezone.utc).isoformat(),
      "products":len(products),"gwp_total_records":len(gwp),"reference_variants":len(variants),
      "synthetic_records":0,"pdf_visual_qa_complete":not qa_bad,"mapping_decisions_complete":not map_bad,
      "normalisation_decisions_complete":not rule_bad,"errors":errors,"warnings":warnings,
      "release_eligible":not errors and not warnings,
      "comparability_note":"Original EPD-declared units are retained. Do not compare different functional units/reference thicknesses as equivalent. Module D remains separate.",
      "release_gate":"All PDF reviews, identity decisions and normalisation decisions require explicit human sign-off."}
    p["release"].mkdir(parents=True,exist_ok=True)
    (p["release"]/"epd_release_validation_report_v1.3.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2)); return 0 if report["release_eligible"] else 2
def build(r):
    validate(r); p=paths(r)
    report=json.loads((p["release"]/"epd_release_validation_report_v1.3.json").read_text(encoding="utf-8"))
    if not report["release_eligible"]:
        print("RELEASE BLOCKED. Resolve all warnings and errors; do not bypass review gates."); return 2
    dest=p["release"]/"EPD_Environmental_Validated_Release_v1.3"
    if dest.exists(): shutil.rmtree(dest)
    dest.mkdir(parents=True)
    for k in ("products","gwp","variants","mapping","rules","qa"): shutil.copy2(p[k],dest/p[k].name)
    manifest={"release":"EPD_Environmental_Validated_Release_v1.3","created_utc":datetime.now(timezone.utc).isoformat(),
      "counts":{"products":report["products"],"gwp_module_records":report["gwp_total_records"],"reference_variants":report["reference_variants"]},
      "governance":"No synthetic records. Original EPD-declared units retained. Module D separate. No inferred product mappings.",
      "sha256":{f.name:sha256(f) for f in dest.iterdir() if f.is_file()}}
    (dest/"RELEASE_MANIFEST.json").write_text(json.dumps(manifest,indent=2),encoding="utf-8")
    print("Validated release created:",dest); return 0
def main():
    a=argparse.ArgumentParser(); a.add_argument("command",choices=["prepare-review","validate","build-release"]); a.add_argument("--dataset-root",required=True)
    x=a.parse_args(); r=Path(x.dataset_root).resolve()
    if x.command=="prepare-review": prepare(r); return 0
    if x.command=="validate": return validate(r)
    return build(r)
if __name__=="__main__": raise SystemExit(main())
