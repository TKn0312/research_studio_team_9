"""
SpecSynth AI — Group 3 Stage 2
Feature engineering and dataset validation.

Reads Stage 1's unified training candidates and produces:
- feature completeness / missingness report
- target distribution summary
- data-source comparison
- assembly-family counts
- numeric feature correlations
- leakage and eligibility checks
- EDA charts

No records are silently dropped or imputed. No target values are created.
"""
from pathlib import Path
import argparse, json
import numpy as np
import pandas as pd
import matplotlib.pyplot as plt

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
TARGET = "target_u_value_w_m2k"
GROUP = "assembly_group"

def safe_stats(series):
    s = pd.to_numeric(series, errors="coerce").dropna()
    if s.empty:
        return {"count": 0, "mean": None, "std": None, "min": None, "q25": None, "median": None, "q75": None, "max": None}
    return {
        "count": int(s.count()), "mean": float(s.mean()), "std": float(s.std()) if s.count()>1 else 0.0,
        "min": float(s.min()), "q25": float(s.quantile(.25)), "median": float(s.median()),
        "q75": float(s.quantile(.75)), "max": float(s.max())
    }

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--input", default="../01_Input_Reference/uvalue_training_candidates.csv")
    ap.add_argument("--output-dir", default="../03_Output")
    args = ap.parse_args()
    here = Path(__file__).resolve().parent
    input_path = (here / args.input).resolve()
    output = (here / args.output_dir).resolve()
    output.mkdir(parents=True, exist_ok=True)

    df = pd.read_csv(input_path)
    required = [TARGET, GROUP, "source_dataset", "data_class", *FEATURES]
    missing_cols = [c for c in required if c not in df.columns]
    if missing_cols:
        raise ValueError(f"Input missing required columns: {missing_cols}")

    for col in FEATURES + [TARGET]:
        df[col] = pd.to_numeric(df[col], errors="coerce")

    # Feature audit: keep all features, report missingness and constant columns.
    feature_rows = []
    for col in FEATURES:
        s = df[col]
        feature_rows.append({
            "feature": col,
            "non_missing": int(s.notna().sum()),
            "missing": int(s.isna().sum()),
            "missing_pct": float(s.isna().mean()*100),
            "unique_non_missing": int(s.nunique(dropna=True)),
            "constant_or_all_missing": bool(s.nunique(dropna=True) <= 1)
        })
    feature_audit = pd.DataFrame(feature_rows)
    feature_audit.to_csv(output/"feature_completeness.csv", index=False)

    # Target stats and data source / class summaries.
    target_overall = safe_stats(df[TARGET])
    by_source = []
    for name, part in df.groupby("source_dataset", dropna=False):
        by_source.append({"source_dataset": str(name), **safe_stats(part[TARGET])})
    by_class = []
    for name, part in df.groupby("data_class", dropna=False):
        by_class.append({"data_class": str(name), **safe_stats(part[TARGET])})
    pd.DataFrame(by_source).to_csv(output/"target_distribution_by_source.csv", index=False)
    pd.DataFrame(by_class).to_csv(output/"target_distribution_by_class.csv", index=False)

    # Assembly family representation.
    family = (df.groupby(GROUP, dropna=False)
                .agg(records=(TARGET, "size"),
                     source_count=("source_dataset", "nunique"),
                     data_classes=("data_class", lambda x: "|".join(sorted(set(map(str,x))))))
                .reset_index()
                .sort_values(["records", GROUP], ascending=[False, True]))
    family.to_csv(output/"assembly_family_counts.csv", index=False)

    # Correlation only across numeric columns; pairwise-complete observations.
    numeric = df[FEATURES + [TARGET]].corr(numeric_only=True)
    numeric.to_csv(output/"numeric_feature_target_correlations.csv")

    # Basic integrity checks.
    checks = {
        "row_count": int(len(df)),
        "target_missing": int(df[TARGET].isna().sum()),
        "target_non_positive": int((df[TARGET].dropna() <= 0).sum()),
        "missing_group": int(df[GROUP].isna().sum()),
        "duplicate_record_id": int(df["record_id"].duplicated().sum()) if "record_id" in df else None,
        "total_resistance_feature_present": any(c.lower() in {"r_total_m2k_w","totalresistancem2k_w","r_total_m2k_w"} for c in df.columns),
        "target_leakage_flag_all_true": bool(df["target_leakage_excluded"].fillna(False).astype(bool).all()) if "target_leakage_excluded" in df else False,
        "features_all_missing": feature_audit.loc[feature_audit["non_missing"]==0, "feature"].tolist(),
        "features_constant_or_all_missing": feature_audit.loc[feature_audit["constant_or_all_missing"], "feature"].tolist(),
        "rows_with_all_features_missing": int(df[FEATURES].isna().all(axis=1).sum()),
    }

    # Visualisations
    plt.figure()
    df[TARGET].dropna().hist(bins=30)
    plt.xlabel("U-value (W/m²K)")
    plt.ylabel("Record count")
    plt.title("U-value distribution — all training candidates")
    plt.tight_layout()
    plt.savefig(output/"uvalue_distribution_all.png", dpi=160)
    plt.close()

    plt.figure()
    groups = [p[TARGET].dropna().values for _,p in df.groupby("data_class")]
    labels = [str(k) for k,_ in df.groupby("data_class")]
    if groups:
        plt.boxplot(groups, tick_labels=labels, showfliers=True)
        plt.xticks(rotation=20, ha="right")
    plt.ylabel("U-value (W/m²K)")
    plt.title("U-value by data class")
    plt.tight_layout()
    plt.savefig(output/"uvalue_by_data_class.png", dpi=160)
    plt.close()

    plt.figure()
    plot_data = feature_audit.sort_values("missing_pct", ascending=False)
    plt.bar(plot_data["feature"], plot_data["missing_pct"])
    plt.ylabel("Missing values (%)")
    plt.title("Feature missingness")
    plt.xticks(rotation=45, ha="right")
    plt.tight_layout()
    plt.savefig(output/"feature_missingness.png", dpi=160)
    plt.close()

    report = {
        "stage": "Group 3 Stage 2 — Feature Engineering & Dataset Validation",
        "input_file": str(input_path),
        "row_count": int(len(df)),
        "assembly_group_count": int(df[GROUP].nunique(dropna=True)),
        "data_class_counts": {str(k): int(v) for k,v in df["data_class"].value_counts(dropna=False).items()},
        "source_dataset_counts": {str(k): int(v) for k,v in df["source_dataset"].value_counts(dropna=False).items()},
        "target_u_value_w_m2k": target_overall,
        "feature_audit": feature_rows,
        "integrity_checks": checks,
        "interpretation_notes": [
            "The 77-record ThermalEngine baseline has no values for several of the detailed layer features in this unified schema; this is expected from the source table and is not filled here.",
            "Synthetic scenario records contain detailed substrate, insulation and lining features; source classes must remain distinguishable.",
            "Correlations are descriptive and do not establish causation.",
            "A pooled correlation can be dominated by the 720 synthetic records; inspect per-source results before modelling.",
            "Features with 100% missingness cannot be used by a standard estimator without a deliberate feature redesign or removal.",
            "Do not use total thermal resistance as an input when predicting U-value.",
            "Use group-aware validation and keep preprocessing/imputation inside each training fold.",
            "This dataset's labels are computational/synthetic, not measured in-situ building performance."
        ],
        "recommended_next_action": "Define a modelling feature set based on non-missing features, then run source-aware grouped baseline experiments. Do not train on all features blindly."
    }
    (output/"stage2_validation_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")

    print(json.dumps({
        "rows_analysed": report["row_count"],
        "assembly_groups": report["assembly_group_count"],
        "feature_columns_audited": len(FEATURES),
        "features_all_missing": checks["features_all_missing"],
        "features_constant_or_all_missing": checks["features_constant_or_all_missing"],
        "output_dir": str(output)
    }, indent=2))

if __name__ == "__main__":
    main()
