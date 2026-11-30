#!/usr/bin/env python3
"""Validate and merge ThermalEngine-exported results into the candidate queue."""
import json,argparse,math
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def read(p): return json.loads(Path(p).read_text(encoding='utf-8'))
def main():
 ap=argparse.ArgumentParser(); ap.add_argument('--results',required=True,help='JSON exported by the existing ThermalEngine'); a=ap.parse_args()
 queue=read(ROOT/'02_Datasets/Generated/thermal_engine_input_queue.json'); results=read(a.results); results=results.get('records',results)
 byid={r['assembly_id']:r for r in results}; merged=[]; missing=[]
 for row in queue['records']:
  r=byid.get(row['assembly_id'])
  if not r: missing.append(row['assembly_id']); merged.append(row); continue
  row.update({k:r.get(k) for k in ['thermal_engine_status','thermal_engine_version','u_value_W_m2K','total_resistance_m2K_W','calculation_method','calculation_warnings','source_kind','calculation_timestamp']})
  u=row.get('u_value_W_m2K'); row['training_eligible']=bool(row.get('thermal_engine_status')=='completed' and isinstance(u,(int,float)) and math.isfinite(u) and u>0 and row.get('source_kind') in ('thermal_engine_export','measured_test'))
  merged.append(row)
 out=ROOT/'02_Datasets/Training/thermal_simulation_records.json'; out.parent.mkdir(parents=True,exist_ok=True); out.write_text(json.dumps({'schema_version':'1.0.0','record_count':len(merged),'training_eligible_count':sum(x.get('training_eligible',False) for x in merged),'missing_result_count':len(missing),'records':merged},indent=2),encoding='utf-8')
 print('Merged records:',len(merged),'eligible:',sum(x.get('training_eligible',False) for x in merged),'without results:',len(missing)); print('Output:',out)
if __name__=='__main__': main()
