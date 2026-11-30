"""
SpecSynth AI — Group 3 Stage 3: Feature Selection
Creates controlled modelling datasets for two experiments.

A: Synthetic-only model development (80 synthetic assembly groups).
B: Cross-source evaluation preparation (synthetic training; ThermalEngine
   evaluation) using only shared features available in both sources.

No target values are created, no rows are imputed, and the source file is not modified.
"""
from pathlib import Path
import argparse, json
import pandas as pd
import numpy as np

TARGET="target_u_value_w_m2k"
GROUP="assembly_group"
SOURCE="data_class"

A_FULL=[
 "substrate_resistance_m2k_w",
 "substrate_thickness_mm",
 "insulation_thickness_mm",
 "insulation_lambda_w_mk",
 "lining_thickness_mm",
 "lining_lambda_w_mk",
 "total_thickness_mm",
]
A_COMPACT=[
 "substrate_resistance_m2k_w",
 "insulation_thickness_mm",
 "insulation_lambda_w_mk",
 "lining_thickness_mm",
 "lining_lambda_w_mk",
]
B_SHARED=["insulation_thickness_mm","total_thickness_mm"]
B_ABLATION=["insulation_thickness_mm"]

def audit_feature_set(df, features, name):
    missing={c:int(df[c].isna().sum()) for c in features}
    return {
      "name":name,
      "features":features,
      "rows":int(len(df)),
      "groups":int(df[GROUP].nunique()),
      "missing_by_feature":missing,
      "rows_complete":int(df[features].notna().all(axis=1).sum()),
      "rows_with_missing":int(df[features].isna().any(axis=1).sum()),
      "unique_values":{c:int(df[c].nunique(dropna=True)) for c in features}
    }

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("--input",default="../01_Input_Reference/uvalue_training_candidates.csv")
    ap.add_argument("--output-dir",default="../03_Output")
    args=ap.parse_args()
    here=Path(__file__).resolve().parent
    inp=(here/args.input).resolve()
    out=(here/args.output_dir).resolve()
    out.mkdir(parents=True,exist_ok=True)
    df=pd.read_csv(inp)

    required=[TARGET,GROUP,SOURCE,*set(A_FULL+B_SHARED)]
    missing=[c for c in required if c not in df.columns]
    if missing: raise ValueError(f"Missing required columns: {missing}")

    syn=df[df[SOURCE]=="SYNTHETIC_SCENARIO_SIMULATION"].copy()
    eng=df[df[SOURCE]=="thermalengine_baseline"].copy()

    # Experiment A: keep synthetic rows only, where the detailed features exist.
    a=syn[["record_id",GROUP,SOURCE,"data_class","synthetic_record",*A_FULL,TARGET,
           "target_provenance","data_quality_weight"]].copy()
    a.to_csv(out/"experiment_A_synthetic_full_features.csv",index=False)

    ac=syn[["record_id",GROUP,SOURCE,"data_class","synthetic_record",*A_COMPACT,TARGET,
            "target_provenance","data_quality_weight"]].copy()
    ac.to_csv(out/"experiment_A_synthetic_compact_features.csv",index=False)

    # Experiment B: common feature inputs only; training and evaluation are separate files.
    train=syn[["record_id",GROUP,SOURCE,*B_SHARED,TARGET,"target_provenance"]].copy()
    test=eng[["record_id",GROUP,SOURCE,*B_SHARED,TARGET,"target_provenance"]].copy()
    train.to_csv(out/"experiment_B_synthetic_train_shared_features.csv",index=False)
    test.to_csv(out/"experiment_B_thermalengine_evaluation_shared_features.csv",index=False)

    # Ablation to test whether total thickness adds signal beyond insulation thickness.
    train_ab=syn[["record_id",GROUP,SOURCE,*B_ABLATION,TARGET]].copy()
    test_ab=eng[["record_id",GROUP,SOURCE,*B_ABLATION,TARGET]].copy()
    train_ab.to_csv(out/"experiment_B_ablation_train_insulation_only.csv",index=False)
    test_ab.to_csv(out/"experiment_B_ablation_test_insulation_only.csv",index=False)

    # Descriptive correlations only within synthetic data, avoiding pooled-source distortion.
    corr=syn[A_FULL+[TARGET]].corr(numeric_only=True)
    corr.to_csv(out/"experiment_A_synthetic_correlations.csv")

    sets=[
      audit_feature_set(syn,A_FULL,"A_full_detailed"),
      audit_feature_set(syn,A_COMPACT,"A_compact_detailed"),
      audit_feature_set(train,B_SHARED,"B_shared_features_synthetic_train"),
      audit_feature_set(test,B_SHARED,"B_shared_features_thermalengine_test"),
      audit_feature_set(train_ab,B_ABLATION,"B_insulation_only_synthetic_train"),
      audit_feature_set(test_ab,B_ABLATION,"B_insulation_only_thermalengine_test"),
    ]
    report={
      "stage":"Group 3 Stage 3 — Feature Selection",
      "input_rows":int(len(df)),
      "synthetic_rows":int(len(syn)),
      "thermalengine_rows":int(len(eng)),
      "synthetic_assembly_groups":int(syn[GROUP].nunique()),
      "thermalengine_assembly_groups":int(eng[GROUP].nunique()),
      "target":TARGET,
      "excluded_features":{
        "number_of_layers":"Constant in all 797 candidates; no discriminative variation.",
        "total_thermal_resistance":"Excluded because U-value is mathematically derived from total resistance (U=1/R)."
      },
      "experiment_design":{
        "A":"Synthetic-only development. Compare full seven-feature set against compact five-feature set. Use grouped CV by assembly_group.",
        "B":"Train on synthetic scenarios and evaluate separately on ThermalEngine records using only insulation thickness and total thickness, which are populated in both partitions.",
        "B_ablation":"Repeat Experiment B with insulation thickness only to test whether total thickness adds useful information."
      },
      "feature_set_audits":sets,
      "correlation_matrix_file":"experiment_A_synthetic_correlations.csv",
      "cautions":[
        "Experiment B is a cross-source transfer test, not a conventional random holdout. ThermalEngine labels are deterministic calculations.",
        "ThermalEngine contains only seven assembly groups; report this small evaluation base and do not overstate generalisation.",
        "The two shared features are correlated; compare the two-feature model with the insulation-only ablation.",
        "No imputation is required for the selected feature sets; rows with unexpected missing values should trigger an error in the training pipeline.",
        "Do not mix the Experiment B ThermalEngine evaluation records into training.",
        "Synthetic-only model scores describe performance on the synthetic design space, not measured building performance."
      ],
      "next_step":"Use these feature-set files in Stage 4 model benchmarking. Keep Experiment A and B results separate."
    }
    (out/"stage3_feature_selection_report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps({
      "synthetic_rows":len(syn),
      "synthetic_groups":syn[GROUP].nunique(),
      "thermalengine_rows":len(eng),
      "thermalengine_groups":eng[GROUP].nunique(),
      "experiment_A_full_features":len(A_FULL),
      "experiment_A_compact_features":len(A_COMPACT),
      "experiment_B_shared_features":B_SHARED,
      "output_dir":str(out)
    },indent=2))

if __name__=="__main__": main()
