#!/usr/bin/env python3
"""Train a baseline ML surrogate only from genuine ThermalEngine/measured labels.
Requires: pip install pandas scikit-learn joblib
No synthetic labels are generated here. Group split by template_id reduces leakage.
"""
import json,argparse
from pathlib import Path
import pandas as pd
from sklearn.ensemble import RandomForestRegressor
from sklearn.model_selection import GroupShuffleSplit
from sklearn.metrics import mean_absolute_error,mean_squared_error,r2_score
import joblib
ROOT=Path(__file__).resolve().parents[1]
def main():
 ap=argparse.ArgumentParser(); ap.add_argument('--min-records',type=int,default=30); a=ap.parse_args()
 p=ROOT/'02_Datasets/Training/thermal_simulation_records.json'
 if not p.exists(): raise SystemExit('Missing training records. Run import_thermal_engine_results.py after ThermalEngine export.')
 data=json.loads(p.read_text(encoding='utf-8')); rows=[r for r in data['records'] if r.get('training_eligible')]
 if len(rows)<a.min_records: raise SystemExit(f'Only {len(rows)} valid labels; need at least {a.min_records}. Do not train on unlabelled or invented data.')
 # Features aggregated from layers; avoid product IDs as memorisation shortcuts.
 X=[]; y=[]; groups=[]
 for r in rows:
  layers=r.get('layers',[]); ins=[x for x in layers if x.get('role')=='insulation']
  sub=[x for x in layers if x.get('role')=='substrate']
  lining=[x for x in layers if x.get('role')=='interior_lining']
  def val(items,key):
   v=items[0].get(key) if items else None
   return float(v) if isinstance(v,(int,float)) else 0.0
  X.append({'insulation_thickness_mm':val(ins,'thickness_mm'),'insulation_lambda_W_mK':val(ins,'thermal_conductivity_W_mK'),'substrate_thickness_mm':val(sub,'thickness_mm'),'substrate_lambda_W_mK':val(sub,'thermal_conductivity_W_mK'),'lining_thickness_mm':val(lining,'thickness_mm'),'layer_count':len(layers)})
  y.append(float(r['u_value_W_m2K'])); groups.append(r.get('template_id','unknown'))
 df=pd.DataFrame(X); splitter=GroupShuffleSplit(n_splits=1,test_size=0.25,random_state=42)
 try: tr,te=next(splitter.split(df,y,groups))
 except ValueError: raise SystemExit('Not enough distinct template groups for leakage-resistant split. Add more independently evaluated template families.')
 model=RandomForestRegressor(n_estimators=300,min_samples_leaf=2,random_state=42,n_jobs=-1); model.fit(df.iloc[tr], [y[i] for i in tr]); pred=model.predict(df.iloc[te]); truth=[y[i] for i in te]
 report={'model':'RandomForestRegressor baseline','records_total':len(rows),'train_count':len(tr),'test_count':len(te),'group_split':'template_id','MAE_W_m2K':mean_absolute_error(truth,pred),'RMSE_W_m2K':mean_squared_error(truth,pred)**0.5,'R2':r2_score(truth,pred) if len(truth)>1 else None,'warning':'Research surrogate only. Not a substitute for the validated ThermalEngine or regulatory calculation.'}
 out=ROOT/'07_Reports'; out.mkdir(exist_ok=True); joblib.dump({'model':model,'feature_columns':list(df.columns)},out/'specsynth_uvalue_surrogate.joblib'); (out/'ml_validation_report.json').write_text(json.dumps(report,indent=2),encoding='utf-8'); print(json.dumps(report,indent=2))
if __name__=='__main__': main()
