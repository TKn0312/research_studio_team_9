"""
SpecSynth AI — Group 3 Stage 1
Unified thermal training dataset builder.

Builds a canonical U-value dataset from:
- ThermalEngine baseline records
- Synthetic multi-objective assembly scenarios
- Existing small assembly feature/label tables

Product/variant/EPD tables are retained as source inventories and audited,
but are not converted into U-value training rows unless they contain an
assembly-level U-value target. Missing targets are never fabricated.
"""
from pathlib import Path
import argparse, json
import pandas as pd
import numpy as np

FEATURES = [
    "substrate_resistance_m2k_w",
    "substrate_thickness_mm",
    "insulation_thickness_mm",
    "insulation_lambda_w_mk",
    "lining_thickness_mm",
    "lining_lambda_w_mk",
    "total_thickness_mm",
    "number_of_layers",
]

def first_existing(row, names):
    for name in names:
        if name in row.index and pd.notna(row[name]):
            return row[name]
    return np.nan

def build_baseline(path):
    df = pd.read_csv(path)
    rows = []
    for _, r in df.iterrows():
        rows.append({
            "record_id": r.get("RecordId"),
            "assembly_group": r.get("AssemblyFamilyGroup"),
            "source_dataset": "thermal_surrogate_baseline_v2",
            "data_class": "thermalengine_baseline",
            "synthetic_record": False,
            "target_u_value_w_m2k": r.get("UValue_Wm2K"),
            "substrate_resistance_m2k_w": np.nan, # not separately provided in this table
            "substrate_thickness_mm": np.nan,
            "insulation_thickness_mm": r.get("InsulationThicknessMm"),
            "insulation_lambda_w_mk": np.nan,
            "lining_thickness_mm": np.nan,
            "lining_lambda_w_mk": np.nan,
            "total_thickness_mm": r.get("TotalThicknessMm"),
            "number_of_layers": r.get("NumberOfLayers"),
            "target_provenance": r.get("TargetProvenance"),
            "quality_status": "valid" if bool(r.get("IsThermalCalculationValid", False)) else "review",
            "training_use": r.get("TrainingUse"),
            "source_record_id": r.get("CandidateId"),
            "notes": r.get("QualityWarnings"),
        })
    return rows

def build_synthetic(path):
    df = pd.read_csv(path)
    rows = []
    for _, r in df.iterrows():
        rows.append({
            "record_id": r.get("simulation_id"),
            "assembly_group": r.get("assembly_family_group"),
            "source_dataset": "synthetic_multiobjective_assembly_scenarios_v1.0",
            "data_class": str(r.get("data_class", "synthetic")),
            "synthetic_record": True,
            "target_u_value_w_m2k": r.get("u_value_w_m2k"),
            "substrate_resistance_m2k_w": r.get("substrate_resistance_m2k_w"),
            "substrate_thickness_mm": r.get("substrate_thickness_mm"),
            "insulation_thickness_mm": r.get("insulation_thickness_mm"),
            "insulation_lambda_w_mk": r.get("insulation_lambda_w_mk"),
            "lining_thickness_mm": r.get("lining_thickness_mm"),
            "lining_lambda_w_mk": r.get("lining_lambda_w_mk"),
            "total_thickness_mm": r.get("total_thickness_mm"),
            "number_of_layers": 3,
            "target_provenance": r.get("target_provenance"),
            "quality_status": "valid" if str(r.get("compatibility_status", "")).lower() in ("compatible", "valid", "pass") else str(r.get("compatibility_status", "review")),
            "training_use": r.get("use_restriction"),
            "source_record_id": r.get("simulation_id"),
            "notes": "Synthetic scenario; use for academic modelling and sensitivity experiments.",
        })
    return rows

def build_small_assembly_table(features_path, labels_path):
    if not features_path.exists() or not labels_path.exists():
        return []
    f = pd.read_csv(features_path)
    l = pd.read_csv(labels_path)
    merged = f.merge(l, on="assembly_id", how="inner", suffixes=("", "_label"))
    rows = []
    for _, r in merged.iterrows():
        rows.append({
            "record_id": r["assembly_id"],
            "assembly_group": r["assembly_id"],
            "source_dataset": "Assembly_Features+Assembly_Performance_Labels",
            "data_class": str(r.get("label_source", "existing_assembly_reference")),
            "synthetic_record": False,
            "target_u_value_w_m2k": r.get("U_value_Wm2K"),
            "substrate_resistance_m2k_w": np.nan,
            "substrate_thickness_mm": np.nan,
            "insulation_thickness_mm": r.get("insulation_thickness_mm"),
            "insulation_lambda_w_mk": r.get("insulation_lambda_W_mK"),
            "lining_thickness_mm": np.nan,
            "lining_lambda_w_mk": r.get("lining_lambda_WmK"),
            "total_thickness_mm": r.get("total_thickness_mm"),
            "number_of_layers": r.get("layer_count"),
            "target_provenance": r.get("label_source"),
            "quality_status": str(r.get("label_status", "review")),
            "training_use": r.get("use_restriction"),
            "source_record_id": r["assembly_id"],
            "notes": str(r.get("calculation_status", "")),
        })
    return rows

def audit_inventory(input_dir):
    inventory = {}
    for filename in [
        "product_master_verified_v1.2.0.csv",
        "product_variants_verified_v1.2.0.csv",
        "synthetic_product_archetypes_v1.0.csv",
        "synthetic_product_variants_v1.0.csv",
        "epd_candidate_products.csv",
    ]:
        p = input_dir / filename
        if p.exists():
            d = pd.read_csv(p)
            inventory[filename] = {
                "rows": int(len(d)),
                "columns": list(d.columns),
                "note": "Inventory retained for later feature joins; not automatically treated as assembly-level U-value labels."
            }
    return inventory

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--input-dir", default="../01_Source_Data")
    ap.add_argument("--output-dir", default="../03_Output")
    args = ap.parse_args()
    input_dir = (Path(__file__).resolve().parent / args.input_dir).resolve()
    output_dir = (Path(__file__).resolve().parent / args.output_dir).resolve()
    output_dir.mkdir(parents=True, exist_ok=True)

    rows = []
    baseline = input_dir / "thermal_surrogate_baseline_v2.csv"
    synthetic = input_dir / "synthetic_multiobjective_assembly_scenarios_v1.0.csv"
    if baseline.exists(): rows.extend(build_baseline(baseline))
    if synthetic.exists(): rows.extend(build_synthetic(synthetic))
    rows.extend(build_small_assembly_table(
        input_dir / "Assembly_Features.csv",
        input_dir / "Assembly_Performance_Labels.csv"
    ))

    if not rows:
        raise SystemExit("No supported assembly datasets found in input directory.")

    df = pd.DataFrame(rows)
    for col in FEATURES + ["target_u_value_w_m2k"]:
        if col not in df: df[col] = np.nan
        df[col] = pd.to_numeric(df[col], errors="coerce")

    # Preserve all records in the consolidated audit table. A row is trainable
    # for U-value only if its target is present and finite.
    df["has_target"] = df["target_u_value_w_m2k"].notna() & np.isfinite(df["target_u_value_w_m2k"])
    df["has_any_feature"] = df[FEATURES].notna().any(axis=1)
    df["eligible_for_uvalue_training"] = df["has_target"] & df["has_any_feature"]
    df["missing_feature_count"] = df[FEATURES].isna().sum(axis=1)
    df["target_leakage_excluded"] = True  # total resistance is intentionally not an input feature
    df["data_quality_weight"] = df["data_class"].map({
        "verified": 1.0,
        "thermalengine_baseline": 1.0,
        "synthetic": 0.5,
        "synthetic_scenario": 0.5,
        "unverified": 0.25,
    }).fillna(0.5)

    # Stable, documented ordering
    columns = [
        "record_id", "assembly_group", "source_dataset", "data_class", "synthetic_record",
        *FEATURES, "target_u_value_w_m2k", "target_provenance", "quality_status",
        "training_use", "source_record_id", "notes", "has_target", "has_any_feature",
        "eligible_for_uvalue_training", "missing_feature_count", "target_leakage_excluded",
        "data_quality_weight"
    ]
    df = df[columns]
    df.to_csv(output_dir / "unified_thermal_training_dataset.csv", index=False)

    train = df[df["eligible_for_uvalue_training"]].copy()
    train.to_csv(output_dir / "uvalue_training_candidates.csv", index=False)

    counts = df.groupby(["source_dataset", "data_class"], dropna=False).size().reset_index(name="records")
    target_counts = df.groupby(["source_dataset", "has_target"]).size().reset_index(name="records")
    report = {
        "builder_version": "1.0.0",
        "purpose": "Academic dataset consolidation for U-value surrogate modelling.",
        "total_records": int(len(df)),
        "records_with_target": int(df["has_target"].sum()),
        "eligible_for_uvalue_training": int(df["eligible_for_uvalue_training"].sum()),
        "records_without_target": int((~df["has_target"]).sum()),
        "records_with_no_features": int((~df["has_any_feature"]).sum()),
        "assembly_groups": int(df["assembly_group"].nunique(dropna=True)),
        "feature_columns": FEATURES,
        "target_column": "target_u_value_w_m2k",
        "excluded_from_features": ["r_total_m2k_w", "TotalResistanceM2K_W", "R_total_m2K_W"],
        "source_breakdown": counts.to_dict(orient="records"),
        "target_availability": target_counts.to_dict(orient="records"),
        "product_inventory_audit": audit_inventory(input_dir),
        "limitations": [
            "ThermalEngine outputs are deterministic computational labels, not measured building performance.",
            "Synthetic scenarios are suitable for academic model development and sensitivity experiments, not proof of real-world generalisation.",
            "Unverified or incomplete product records without assembly-level U-value targets are retained in source inventories but are not invented into labelled training rows.",
            "A low data_quality_weight is a proposed training weight, not a verified statistical confidence score.",
            "Use grouped validation by assembly_group and report metrics separately by data_class.",
            "The builder does not silently impute missing values; imputation belongs inside each training fold to prevent leakage."
        ]
    }
    (output_dir / "dataset_build_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    counts.to_csv(output_dir / "source_breakdown.csv", index=False)
    print(json.dumps({
        "total_records": report["total_records"],
        "records_with_target": report["records_with_target"],
        "eligible_for_uvalue_training": report["eligible_for_uvalue_training"],
        "assembly_groups": report["assembly_groups"],
        "output_dir": str(output_dir)
    }, indent=2))

if __name__ == "__main__":
    main()
