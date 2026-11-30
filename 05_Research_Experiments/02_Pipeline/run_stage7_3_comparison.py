"""Reproduce Stage 7.3: Random Forest B Shared vs 77 ThermalEngine baseline records."""
from pathlib import Path
import json, joblib, pandas as pd, numpy as np
from sklearn.metrics import mean_absolute_error, mean_squared_error, r2_score
ROOT=Path(__file__).resolve().parents[1]
DATA=pd.read_csv(ROOT/"01_Input_Data"/"thermalengine_evaluation_records.csv")
MODEL=joblib.load(ROOT/"01_Input_Data"/"random_forest_B_shared.joblib")
FEATURES=["insulation_thickness_mm","total_thickness_mm"]
y=DATA["target_u_value_w_m2k"].astype(float)
pred=MODEL.predict(DATA[FEATURES])
report={
 "stage":"Group 3 Stage 7.3 — Cross-source comparison against ThermalEngine baseline",
 "model":"Random Forest B Shared",
 "evaluation_records":int(len(DATA)),
 "evaluation_groups":int(DATA["assembly_group"].nunique()),
 "metrics":{
  "MAE":float(mean_absolute_error(y,pred)),
  "RMSE":float(np.sqrt(mean_squared_error(y,pred))),
  "R2":float(r2_score(y,pred))
 },
 "scope_note":"This validates the shared-feature Random Forest comparator, not the XGBoost A Compact surrogate in Stage 7.2.",
 "interpretation":"ThermalEngine is a deterministic calculation reference, not measured real-world data."
}
(ROOT/"03_Output"/"stage7_3_metrics_report.json").write_text(json.dumps(report,indent=2))
print(json.dumps(report,indent=2))
