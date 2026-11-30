from pathlib import Path
import json
import numpy as np
import pandas as pd
import matplotlib.pyplot as plt

ROOT = Path(__file__).resolve().parents[1]
INP = ROOT / "01_Input_Reference"
OUT = ROOT / "03_Output"
OUT.mkdir(exist_ok=True)

def load(name):
    p = INP / name
    if not p.exists():
        raise FileNotFoundError(f"Missing {p}. Copy the Stage 4 output files into 01_Input_Reference.")
    return pd.read_csv(p)

def metrics(g, actual="actual_u_value", pred="predicted_u_value"):
    err = g[pred] - g[actual]
    mae = float(np.mean(np.abs(err)))
    rmse = float(np.sqrt(np.mean(err**2)))
    denom = float(np.sum((g[actual] - g[actual].mean())**2))
    r2 = float(1 - np.sum(err**2)/denom) if denom > 0 else None
    return pd.Series({"records":len(g),"MAE":mae,"RMSE":rmse,"R2":r2,"mean_error_bias":float(err.mean()),"max_absolute_error":float(np.max(np.abs(err)))})

A = load("experiment_A_oof_predictions.csv")
B = load("experiment_B_thermalengine_predictions.csv")
F = load("experiment_A_fold_metrics.csv")
AS = load("experiment_A_model_summary.csv")
BS = load("experiment_B_cross_source_metrics.csv")

# Prediction-level diagnostics
A["signed_error"] = A.predicted_u_value - A.actual_u_value
B["signed_error"] = B.predicted_u_value - B.actual_u_value
A.groupby("experiment").apply(metrics, include_groups=False).reset_index().to_csv(OUT/"stage5_experiment_A_diagnostics.csv",index=False)
B.groupby("experiment").apply(metrics, include_groups=False).reset_index().to_csv(OUT/"stage5_experiment_B_diagnostics.csv",index=False)

# Metrics by model / feature set and by ThermalEngine assembly family
A.groupby(["experiment","model"]).apply(metrics, include_groups=False).reset_index().to_csv(OUT/"stage5_A_model_diagnostics.csv",index=False)
B.groupby(["experiment","model"]).apply(metrics, include_groups=False).reset_index().to_csv(OUT/"stage5_B_model_diagnostics.csv",index=False)
B.groupby(["experiment","model","assembly_group"]).apply(metrics, include_groups=False).reset_index().to_csv(OUT/"stage5_B_group_error_diagnostics.csv",index=False)

# Fold reliability and group leakage audit
fold_audit = F.groupby("model").agg(folds=("fold","count"), mean_fold_MAE=("MAE","mean"), std_fold_MAE=("MAE","std"), min_fold_MAE=("MAE","min"), max_fold_MAE=("MAE","max"), group_overlap_folds=("group_overlap",lambda x:int((x.astype(str).str.lower().isin(["true","1"])).sum()))).reset_index()
fold_audit.to_csv(OUT/"stage5_fold_reliability_and_leakage.csv",index=False)

# Plots: top synthetic XGBoost full + compact; cross-source XGBoost shared + ablation
configs=[("A_full","XGBoost","Experiment A — XGBoost, full features"),("A_compact","XGBoost","Experiment A — XGBoost, compact features")]
for exp,model,title in configs:
 g=A[(A.experiment==exp)&(A.model==model)]
 if len(g):
  fig,ax=plt.subplots(figsize=(7,6)); ax.scatter(g.actual_u_value,g.predicted_u_value,alpha=.55,s=18)
  lo=min(g.actual_u_value.min(),g.predicted_u_value.min()); hi=max(g.actual_u_value.max(),g.predicted_u_value.max())
  ax.plot([lo,hi],[lo,hi],linestyle='--'); ax.set(xlabel='Actual U-value (W/m²K)',ylabel='Predicted U-value (W/m²K)',title=title); ax.grid(alpha=.25); fig.tight_layout(); fig.savefig(OUT/f"{exp.lower()}_xgboost_actual_vs_predicted.png",dpi=160); plt.close(fig)
  err=g.predicted_u_value-g.actual_u_value
  fig,ax=plt.subplots(figsize=(7,4)); ax.hist(err,bins=30); ax.set(xlabel='Prediction error (predicted − actual), W/m²K',ylabel='Frequency',title=f"{title} — error distribution"); ax.grid(axis='y',alpha=.25); fig.tight_layout(); fig.savefig(OUT/f"{exp.lower()}_xgboost_error_distribution.png",dpi=160); plt.close(fig)

for exp,title in [("B_cross_source_shared","Experiment B — shared features"),("B_cross_source_insulation_only","Experiment B — insulation-only ablation")]:
 g=B[(B.experiment==exp)&(B.model=="XGBoost")]
 if len(g):
  fig,ax=plt.subplots(figsize=(7,6)); ax.scatter(g.actual_u_value,g.predicted_u_value,alpha=.7,s=28)
  lo=min(g.actual_u_value.min(),g.predicted_u_value.min()); hi=max(g.actual_u_value.max(),g.predicted_u_value.max())
  ax.plot([lo,hi],[lo,hi],linestyle='--'); ax.set(xlabel='ThermalEngine actual U-value (W/m²K)',ylabel='XGBoost predicted U-value (W/m²K)',title=title); ax.grid(alpha=.25); fig.tight_layout(); fig.savefig(OUT/f"{exp.lower()}_xgboost_actual_vs_predicted.png",dpi=160); plt.close(fig)

# Best model references and guardrail summary
bestA=AS.sort_values("MAE").iloc[0].to_dict()
bestB=BS[BS.experiment=="B_cross_source_shared"].sort_values("MAE").iloc[0].to_dict()
report={
 "stage":"Stage 5 — Model Validation & Diagnostics",
 "input_rows":{"experiment_A_oof_predictions":int(len(A)),"experiment_B_predictions":int(len(B)),"experiment_A_fold_rows":int(len(F))},
 "best_A_by_MAE":bestA,
 "best_B_shared_by_MAE":bestB,
 "fold_group_overlap_total":int(fold_audit.group_overlap_folds.sum()),
 "validation_scope":"Diagnostics of the existing Stage 4 held-out predictions. Experiment A is grouped synthetic validation; Experiment B is cross-source evaluation against 77 ThermalEngine records across 7 groups.",
 "limitations":[
  "Synthetic labels are computationally generated and do not establish measured real-world accuracy.",
  "Experiment B has only 77 ThermalEngine records across 7 assembly groups; interpret as preliminary transfer evidence.",
  "Prediction errors and scores are specific to this dataset and split; do not assume performance on unseen real buildings or products.",
  "The model is not yet approved for design decisions or autonomous material selection."
 ],
 "next_decision":"Review error patterns and group-level results, then decide whether to retain XGBoost for a controlled optimisation prototype."
}
(OUT/"stage5_validation_report.json").write_text(json.dumps(report,indent=2),encoding='utf-8')
print(json.dumps({"stage":"Stage 5 validation complete","A_prediction_rows":len(A),"B_prediction_rows":len(B),"fold_rows":len(F),"group_overlap_folds":int(fold_audit.group_overlap_folds.sum()),"best_A_model":bestA.get('model'),"best_A_experiment":bestA.get('experiment'),"best_B_model":bestB.get('model'),"output_dir":str(OUT)},indent=2))
