#!/usr/bin/env python3
"""Compare trained ML predictions with imported ThermalEngine labels."""
import json
from pathlib import Path
import pandas as pd, joblib
from sklearn.metrics import mean_absolute_error,mean_squared_error
ROOT=Path(__file__).resolve().parents[1]
def main():
 modelp=ROOT/'07_Reports/specsynth_uvalue_surrogate.joblib'; datap=ROOT/'02_Datasets/Training/thermal_simulation_records.json'
 if not modelp.exists() or not datap.exists(): raise SystemExit('Train model and import engine results first.')
 pack=joblib.load(modelp); model=pack['model']; rows=[r for r in json.loads(datap.read_text())['records'] if r.get('training_eligible')]
 feats=[]; actual=[]; ids=[]
 for r in rows:
  ls=r.get('layers',[])
  def get(role,key):
   z=next((x for x in ls if x.get('role')==role),{}).get(key); return float(z) if isinstance(z,(int,float)) else 0.0
  feats.append({'insulation_thickness_mm':get('insulation','thickness_mm'),'insulation_lambda_W_mK':get('insulation','thermal_conductivity_W_mK'),'substrate_thickness_mm':get('substrate','thickness_mm'),'substrate_lambda_W_mK':get('substrate','thermal_conductivity_W_mK'),'lining_thickness_mm':get('interior_lining','thickness_mm'),'layer_count':len(ls)})
  actual.append(float(r['u_value_W_m2K'])); ids.append(r['assembly_id'])
 X=pd.DataFrame(feats)[pack['feature_columns']]; pred=model.predict(X); out=[]
 for i in range(len(rows)): out.append({'assembly_id':ids[i],'thermal_engine_u_value_W_m2K':actual[i],'ml_predicted_u_value_W_m2K':float(pred[i]),'absolute_error_W_m2K':abs(actual[i]-float(pred[i]))})
 report={'comparison_count':len(out),'MAE_W_m2K':mean_absolute_error(actual,pred),'RMSE_W_m2K':mean_squared_error(actual,pred)**0.5,'records':out,'warning':'This comparison is diagnostic; training/evaluation independence must be preserved for formal claims.'}
 (ROOT/'07_Reports/engine_vs_ml_comparison.json').write_text(json.dumps(report,indent=2),encoding='utf-8'); print(json.dumps({k:v for k,v in report.items() if k!='records'},indent=2))
if __name__=='__main__': main()
