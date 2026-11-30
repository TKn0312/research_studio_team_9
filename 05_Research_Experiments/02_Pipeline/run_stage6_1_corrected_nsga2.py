"""
Stage 6.1 — Corrected NSGA-II prototype plus exhaustive reference validation.
Academic demonstration only. Uses illustrative carbon/cost and simplified thermal equation.
"""
from pathlib import Path
import json, random, csv

ROOT=Path(__file__).resolve().parents[1]
MATERIALS=json.loads((ROOT/"01_Input_Data"/"illustrative_material_catalogue.json").read_text(encoding="utf-8"))
OUT=ROOT/"03_Output"; OUT.mkdir(exist_ok=True)

POP_SIZE=40
GENERATIONS=60
SEED=42
THICKNESSES=list(range(40,241,10))
MAX_WALL=300

def evaluate(key):
    mi,t=key
    m=MATERIALS[mi]
    r_total=0.20+(t/1000)/m["lambda_W_mK"]+0.08+0.17
    return {
      "u_value_W_m2K":1/r_total,
      "carbon_kgCO2e_m2":m["carbon_kgCO2e_m2_per_mm"]*t+2.5,
      "cost_eur_m2":m["cost_eur_m2_per_mm"]*t+18.0,
      "wall_thickness_mm":150+t+15,
      "feasible":(150+t+15)<=MAX_WALL
    }

def dominates(a,b):
    if a["feasible"] and not b["feasible"]: return True
    if not a["feasible"]: return False
    ks=("u_value_W_m2K","carbon_kgCO2e_m2","cost_eur_m2")
    return all(a[k]<=b[k] for k in ks) and any(a[k]<b[k] for k in ks)

def unique_population(pop):
    seen={}
    for ind in pop:
        seen[ind["key"]]=ind
    return list(seen.values())

def fast_sort(pop):
    fronts=[[]]
    for p in pop:
        p["dominated_count"]=0
        p["dominates_list"]=[]
        for q in pop:
            if p is q: continue
            if dominates(p["obj"],q["obj"]):
                p["dominates_list"].append(q)
            elif dominates(q["obj"],p["obj"]):
                p["dominated_count"]+=1
        if p["dominated_count"]==0:
            p["rank"]=0
            fronts[0].append(p)
    i=0
    while i<len(fronts) and fronts[i]:
        nxt=[]
        for p in fronts[i]:
            for q in p["dominates_list"]:
                q["dominated_count"]-=1
                if q["dominated_count"]==0:
                    q["rank"]=i+1
                    nxt.append(q)
        if nxt: fronts.append(nxt)
        i+=1
    return fronts

def crowding(front):
    for p in front: p["crowding"]=0.0
    if len(front)<=2:
        for p in front: p["crowding"]=float("inf")
        return
    for k in ("u_value_W_m2K","carbon_kgCO2e_m2","cost_eur_m2"):
        ordered=sorted(front,key=lambda x:x["obj"][k])
        ordered[0]["crowding"]=ordered[-1]["crowding"]=float("inf")
        lo,hi=ordered[0]["obj"][k],ordered[-1]["obj"][k]
        if hi==lo: continue
        for i in range(1,len(ordered)-1):
            if ordered[i]["crowding"]!=float("inf"):
                ordered[i]["crowding"]+=(ordered[i+1]["obj"][k]-ordered[i-1]["obj"][k])/(hi-lo)

def rank_and_crowd(pop):
    fronts=fast_sort(pop)
    for f in fronts: crowding(f)
    return fronts

def tournament(pop):
    a,b=random.sample(pop,2)
    if a["rank"]<b["rank"]: return a
    if b["rank"]<a["rank"]: return b
    return a if a["crowding"]>=b["crowding"] else b

def make_child(a,b):
    mi=a["key"][0] if random.random()<0.5 else b["key"][0]
    t=a["key"][1] if random.random()<0.5 else b["key"][1]
    if random.random()<0.22: mi=random.randrange(len(MATERIALS))
    if random.random()<0.35: t=random.choice(THICKNESSES)
    return {"key":(mi,t),"obj":evaluate((mi,t))}

def all_keys():
    return [(mi,t) for mi in range(len(MATERIALS)) for t in THICKNESSES]

def select_next(candidates, n):
    candidates=unique_population(candidates)
    # Fill from the finite search space if crossover/mutation produced duplicates.
    existing={x["key"] for x in candidates}
    remaining=[k for k in all_keys() if k not in existing]
    random.shuffle(remaining)
    while len(candidates)<n and remaining:
        k=remaining.pop()
        candidates.append({"key":k,"obj":evaluate(k)})
    fronts=rank_and_crowd(candidates)
    chosen=[]
    for f in fronts:
        f=sorted(f,key=lambda x:x["crowding"],reverse=True)
        take=min(len(f),n-len(chosen))
        chosen.extend(f[:take])
        if len(chosen)>=n: break
    return [{"key":x["key"],"obj":x["obj"]} for x in chosen]

def pareto_rows(pop):
    feasible=[x for x in pop if x["obj"]["feasible"]]
    front=fast_sort(feasible)[0] if feasible else []
    rows=[]
    for x in front:
        mi,t=x["key"]; m=MATERIALS[mi]
        rows.append({"material_id":m["material_id"],"material_label":m["label"],
          "thickness_mm":t,**x["obj"],"carbon_cost_status":m["source_status"]})
    return sorted(rows,key=lambda r:(r["u_value_W_m2K"],r["carbon_kgCO2e_m2"],r["cost_eur_m2"]))

def main():
    random.seed(SEED)
    keys=all_keys()
    # The thickness constraint makes 200 mm the maximum feasible thickness (150+15+t <= 300).
    feasible_keys=[k for k in keys if evaluate(k)["feasible"]]
    initial=random.sample(feasible_keys,POP_SIZE)
    pop=[{"key":k,"obj":evaluate(k)} for k in initial]
    history=[]
    for gen in range(1,GENERATIONS+1):
        rank_and_crowd(pop)  # Recompute rank/crowding before every tournament.
        offspring=[]
        while len(offspring)<POP_SIZE:
            offspring.append(make_child(tournament(pop),tournament(pop)))
        pop=select_next(pop+offspring,POP_SIZE)
        fronts=rank_and_crowd(pop)
        pf=fronts[0] if fronts else []
        history.append({"generation":gen,"population":len(pop),
          "unique_candidates":len({x["key"] for x in pop}),
          "feasible_candidates":sum(x["obj"]["feasible"] for x in pop),
          "pareto_count":len(pf),
          "best_u_value":min(x["obj"]["u_value_W_m2K"] for x in pop),
          "best_carbon":min(x["obj"]["carbon_kgCO2e_m2"] for x in pop),
          "best_cost":min(x["obj"]["cost_eur_m2"] for x in pop)})
    nsga_rows=pareto_rows(pop)

    # Exhaustive reference: all feasible combinations in this small discrete design space.
    exhaustive=[{"key":k,"obj":evaluate(k)} for k in feasible_keys]
    reference_rows=pareto_rows(exhaustive)
    nsga_keys={(r["material_id"],r["thickness_mm"]) for r in nsga_rows}
    ref_keys={(r["material_id"],r["thickness_mm"]) for r in reference_rows}
    report={
      "stage":"Stage 6.1 — Corrected NSGA-II and verification",
      "algorithm":"NSGA-II with rank/crowding tournament selection, elitist environmental selection and duplicate-free population",
      "population":POP_SIZE,"generations":GENERATIONS,"seed":SEED,
      "decision_space_combinations":len(keys),
      "feasible_decision_space_combinations":len(feasible_keys),
      "final_population_unique":len({x["key"] for x in pop}),
      "nsga_pareto_unique_solutions":len(nsga_rows),
      "exhaustive_reference_pareto_solutions":len(reference_rows),
      "nsga_front_coverage_of_exhaustive_reference":len(nsga_keys & ref_keys)/len(ref_keys) if ref_keys else None,
      "nsga_front_matches_exhaustive_reference":nsga_keys==ref_keys,
      "constraint":"150 mm base + insulation + 15 mm lining <= 300 mm",
      "objectives":["minimise U-value","minimise illustrative embodied carbon","minimise illustrative cost"],
      "limitations":["Carbon and cost values are synthetic and illustrative.",
        "Thermal evaluation is simplified and is not the production ThermalEngine.",
        "This small discrete search space is exhaustively enumerated as a reference; NSGA-II is included to demonstrate the evolutionary workflow.",
        "Not for design decisions, compliance or procurement."]
    }
    def write_csv(path,rows):
        if not rows: return
        with path.open("w",newline="",encoding="utf-8") as f:
            w=csv.DictWriter(f,fieldnames=list(rows[0].keys()));w.writeheader();w.writerows(rows)
    write_csv(OUT/"stage6_1_nsga_pareto_front.csv",nsga_rows)
    write_csv(OUT/"stage6_1_exhaustive_reference_front.csv",reference_rows)
    write_csv(OUT/"stage6_1_convergence.csv",history)
    (OUT/"stage6_1_report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2))
if __name__=="__main__": main()
