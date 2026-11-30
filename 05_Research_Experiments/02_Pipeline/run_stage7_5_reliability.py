"""Reproduce Stage 7.5 surrogate sensitivity and Pareto comparison."""
from pathlib import Path
import json, joblib, pandas as pd, numpy as np
ROOT=Path(__file__).resolve().parents[1]
cat=json.loads((ROOT/"01_Input_Data"/"illustrative_material_catalogue.json").read_text())
xgb=joblib.load(ROOT/"01_Input_Data"/"xgboost_A_compact.joblib")
rf=joblib.load(ROOT/"01_Input_Data"/"random_forest_B_shared.joblib")
ta=pd.read_csv(ROOT/"01_Input_Data"/"experiment_A_training_features.csv")
tb=pd.read_csv(ROOT/"01_Input_Data"/"experiment_B_training_features.csv")
rows=[]
for m in cat:
 for t in range(40,241,10):
  if 150+t+15<=300:
   rows.append({"material_id":m["material_id"],"thickness_mm":t,"lambda":m["lambda_W_mK"],
    "carbon_kgCO2e_m2":m["carbon_kgCO2e_m2_per_mm"]*t+2.5,
    "cost_eur_m2":m["cost_eur_m2_per_mm"]*t+18,"total_thickness_mm":150+t+15})
d=pd.DataFrame(rows)
xa=pd.DataFrame({"substrate_resistance_m2k_w":0.20,"insulation_thickness_mm":d.thickness_mm,
 "insulation_lambda_w_mk":d["lambda"],"lining_thickness_mm":15.0,"lining_lambda_w_mk":0.065})
xb=d[["thickness_mm","total_thickness_mm"]].copy()
xb.columns=["insulation_thickness_mm","total_thickness_mm"]
d["xgb_u_value"]=xgb.predict(xa); d["rf_u_value"]=rf.predict(xb)
def front(df,col):
 v=df[[col,"carbon_kgCO2e_m2","cost_eur_m2"]].to_numpy(); keep=np.ones(len(v),bool)
 for i in range(len(v)):
  for j in range(len(v)):
   if i!=j and np.all(v[j]<=v[i]) and np.any(v[j]<v[i]): keep[i]=False; break
 return keep
d["xgb_pareto"]=front(d,"xgb_u_value"); d["rf_pareto"]=front(d,"rf_u_value")
d.to_csv(ROOT/"03_Output"/"all_40_candidate_model_comparison.csv",index=False)
d[d.xgb_pareto].to_csv(ROOT/"03_Output"/"xgboost_pareto_front.csv",index=False)
d[d.rf_pareto].to_csv(ROOT/"03_Output"/"random_forest_pareto_front.csv",index=False)
print("Candidates:",len(d))
print("XGBoost Pareto:",int(d.xgb_pareto.sum()))
print("RF Pareto:",int(d.rf_pareto.sum()))
print("Mean absolute model difference:",float(np.abs(d.xgb_u_value-d.rf_u_value).mean()))
print("Spearman rank correlation:",float(d[["xgb_u_value","rf_u_value"]].corr(method="spearman").iloc[0,1]))
print("XGBoost out-of-domain conductivity candidates:",int((d["lambda"]<float(ta.insulation_lambda_w_mk.min())).sum()))
