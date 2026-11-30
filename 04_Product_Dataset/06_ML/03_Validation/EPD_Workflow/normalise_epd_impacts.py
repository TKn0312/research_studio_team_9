#!/usr/bin/env python
"""
Apply only an EPD-specific, explicitly approved thickness conversion.
No automatic conversion between different thermal resistance targets is made.
Input: approved normalisation rules CSV and source GWP table.
"""
from pathlib import Path
import argparse
import pandas as pd

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("--dataset-root",required=True)
    args=ap.parse_args()
    root=Path(args.dataset_root)
    src=pd.read_csv(root/"01_Source_Extracted/epd_gwp_total_by_module_v1.1.csv")
    rules=pd.read_csv(root/"03_Normalisation/epd_normalisation_rules_template.csv")
    outputs=[]
    for _,r in rules.iterrows():
        pid=r["epd_product_id"]
        rows=src[src.epd_product_id==pid].copy()
        target=r.get("target_thickness_mm")
        factor=r.get("approved_scaling_factor")
        status=str(r.get("normalisation_status",""))
        if status!="APPROVED" or pd.isna(target) or pd.isna(factor):
            continue
        if float(factor)<=0:
            raise ValueError(f"{pid}: scaling factor must be positive.")
        if r["scaling_rule"] not in ["LINEAR_THICKNESS_RULE_STATED_IN_EPD","PRODUCT_SPECIFIC_SCALING_FACTOR_APPROVED"]:
            raise ValueError(f"{pid}: unsupported or unapproved scaling rule.")
        rows["target_thickness_mm"]=float(target)
        rows["applied_scaling_factor"]=float(factor)
        rows["normalised_value"]=rows.declared_value*float(factor)
        rows["normalisation_status"]="APPROVED_EPD_SPECIFIC_SCALING"
        rows["normalisation_note"]="Scaled only after explicit approval in normalisation rules file."
        outputs.append(rows)
    if not outputs:
        print("No approved normalisation rows. No output written. This is expected until PDF QA and rule approval.")
        return
    out=pd.concat(outputs,ignore_index=True)
    out.to_csv(root/"03_Normalisation/epd_gwp_total_normalised.csv",index=False)
    print(f"Wrote {len(out)} rows.")
if __name__=="__main__": main()
