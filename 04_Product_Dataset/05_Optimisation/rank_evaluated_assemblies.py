#!/usr/bin/env python3
"""Rank only assemblies already evaluated by the existing ThermalEngine."""
import json,argparse
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def main():
 ap=argparse.ArgumentParser(); ap.add_argument('--max-u-value',type=float,default=0.30); ap.add_argument('--top',type=int,default=20); a=ap.parse_args()
 p=ROOT/'02_Datasets/Training/thermal_simulation_records.json'
 if not p.exists(): raise SystemExit('Import ThermalEngine results first.')
 rows=json.loads(p.read_text())['records']; valid=[r for r in rows if r.get('training_eligible') and r.get('u_value_W_m2K')<=a.max_u_value]
 valid.sort(key=lambda r:r['u_value_W_m2K']); result=[{'rank':i+1,'assembly_id':r['assembly_id'],'u_value_W_m2K':r['u_value_W_m2K'],'template_id':r['template_id'],'review_status':r.get('assembly_status')} for i,r in enumerate(valid[:a.top])]
 out=ROOT/'07_Reports/ranked_assemblies.json'; out.write_text(json.dumps({'criterion':'lowest ThermalEngine U-value among imported eligible records','max_u_value_W_m2K':a.max_u_value,'results':result},indent=2)); print(json.dumps(result,indent=2))
if __name__=='__main__': main()
