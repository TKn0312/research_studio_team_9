#!/usr/bin/env python3
"""Generate candidate layer stacks and a queue for the existing SpecSynth ThermalEngine.
This script does NOT calculate U-values and does NOT replace ThermalEngine.
"""
import json,itertools,argparse
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def load(p): return json.loads(p.read_text(encoding='utf-8'))
def main():
 ap=argparse.ArgumentParser(); ap.add_argument('--max-insulation-mm',type=int,default=160); ap.add_argument('--limit',type=int,default=5000); a=ap.parse_args()
 db=load(ROOT/'02_Datasets/Development/specsynth_verified_open_products_v1.1.0.json'); ts=load(ROOT/'03_Assembly_Templates/external_wall_templates_v1.0.0.json')
 products={p['product_id']:p for p in db['products']}; rows=[]
 for t in ts['templates']:
  for sid,iid,lid in itertools.product(t['substrate_product_ids'],t['insulation_product_ids'],t['interior_lining_product_ids']):
   s,i,l=products[sid],products[iid],products[lid]
   variants=i.get('variants') or [None]
   for v in variants:
    thick=(v or {}).get('thickness_mm')
    if thick is not None and thick>a.max_insulation_mm: continue
    aid=f"{t['template_id']}__{sid}__{iid}__{(v or {}).get('variant_id','NO_VARIANT')}__{lid}"
    layers=[{'order':1,'role':'substrate','product_id':sid,'variant_id':(s.get('variants') or [{}])[0].get('variant_id'),'thickness_mm':(s.get('variants') or [{}])[0].get('thickness_mm'),'thermal_conductivity_W_mK':(s.get('properties',{}).get('thermal_conductivity_W_mK') or {}).get('value')},
    {'order':2,'role':'insulation','product_id':iid,'variant_id':(v or {}).get('variant_id'),'thickness_mm':thick,'thermal_conductivity_W_mK':(i.get('properties',{}).get('thermal_conductivity_W_mK') or {}).get('value')},
    {'order':3,'role':'interior_lining','product_id':lid,'variant_id':(l.get('variants') or [{}])[0].get('variant_id'),'thickness_mm':(l.get('variants') or [{}])[0].get('thickness_mm'),'thermal_conductivity_W_mK':(l.get('properties',{}).get('thermal_conductivity_W_mK') or {}).get('value')}]
    rows.append({'assembly_id':aid,'template_id':t['template_id'],'template_status':t['status'],'assembly_status':'candidate_requires_system_and_building_physics_review','layers':layers,'thermal_engine_status':'pending','thermal_engine_version':None,'u_value_W_m2K':None,'source_kind':None,'review_notes':t['notes']})
    if len(rows)>=a.limit: break
   if len(rows)>=a.limit: break
  if len(rows)>=a.limit: break
 out=ROOT/'02_Datasets/Generated/thermal_engine_input_queue.json'; out.parent.mkdir(parents=True,exist_ok=True); out.write_text(json.dumps({'dataset_name':'SpecSynth ThermalEngine Input Queue','schema_version':'1.0.0','record_count':len(rows),'records':rows},indent=2),encoding='utf-8')
 print(f'Generated {len(rows)} candidates: {out}')
 print('Next: map each queue record to the existing ThermalEngine input model; export completed results using the result contract in 04_Pipeline/thermal_engine_result_contract.json.')
if __name__=='__main__': main()
