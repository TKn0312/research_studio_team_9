"""Reproduce Stage 7.4 diagnostics from Stage 7.3 prediction output."""
from pathlib import Path
import pandas as pd, numpy as np, json
ROOT=Path(__file__).resolve().parents[1]
df=pd.read_csv(ROOT/"01_Input_Data"/"thermalengine_rf_predictions.csv")
df["signed_error_w_m2k"]=df["rf_predicted_u_value_w_m2k"]-df["target_u_value_w_m2k"]
df["assembly_group"]=df["assembly_group"].astype(str)
df["insulation_product"]=df["assembly_group"].str.split("|").str[1]
g=(df.groupby("assembly_group").agg(records=("record_id","count"),MAE=("absolute_error_w_m2k","mean"),
 RMSE=("signed_error_w_m2k",lambda x:float(np.sqrt(np.mean(x**2)))),
 mean_signed_error=("signed_error_w_m2k","mean"),max_absolute_error=("absolute_error_w_m2k","max")).reset_index())
p=(df.groupby("insulation_product").agg(records=("record_id","count"),MAE=("absolute_error_w_m2k","mean"),
 RMSE=("signed_error_w_m2k",lambda x:float(np.sqrt(np.mean(x**2)))),
 mean_signed_error=("signed_error_w_m2k","mean"),max_absolute_error=("absolute_error_w_m2k","max")).reset_index())
df.to_csv(ROOT/"03_Output"/"record_level_diagnostics.csv",index=False)
g.to_csv(ROOT/"03_Output"/"assembly_group_diagnostics.csv",index=False)
p.to_csv(ROOT/"03_Output"/"insulation_product_diagnostics.csv",index=False)
print("Records:",len(df),"Groups:",df["assembly_group"].nunique())
print("Overall MAE:",df["absolute_error_w_m2k"].mean())
print("Overall RMSE:",np.sqrt(np.mean(df["signed_error_w_m2k"]**2)))
print("\\nGROUP DIAGNOSTICS\\n",g.sort_values("MAE",ascending=False).to_string(index=False))
print("\\nPRODUCT DIAGNOSTICS\\n",p.sort_values("MAE",ascending=False).to_string(index=False))
print("\\nLARGEST ERRORS\\n",df.nlargest(10,"absolute_error_w_m2k")[["record_id","target_u_value_w_m2k","rf_predicted_u_value_w_m2k","absolute_error_w_m2k"]].to_string(index=False))
