"""
SpecSynth AI Group 3 — Stage 6 controlled NSGA-II-style optimisation prototype.

IMPORTANT:
- This is an academic workflow demonstration, not an approved design tool.
- All carbon/cost values in the bundled catalogue are synthetic illustrative values.
- U-value is calculated from a simplified resistance model, not the production ThermalEngine.
- Replace the evaluator and catalogue with validated project data before design use.
"""
from __future__ import annotations
import json, random, csv
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CATALOGUE = ROOT / "01_Input_Data" / "illustrative_material_catalogue.json"
OUT = ROOT / "03_Output"
OUT.mkdir(exist_ok=True)

POP_SIZE = 80
GENERATIONS = 60
SEED = 42
MIN_THICKNESS = 40
MAX_THICKNESS = 240
THICKNESS_STEP = 10
MAX_WALL_THICKNESS = 300

def load_catalogue():
    return json.loads(CATALOGUE.read_text(encoding="utf-8"))

def evaluate(ind, materials):
    """Decision vector: material index and insulation thickness in mm."""
    mat = materials[ind["material_idx"]]
    t = ind["thickness_mm"]
    # Simplified demonstration resistance assumptions (m²K/W).
    r_substrate, r_lining, r_surface = 0.20, 0.08, 0.17
    r_insulation = (t / 1000.0) / mat["lambda_W_mK"]
    total_r = r_substrate + r_insulation + r_lining + r_surface
    u_value = 1.0 / total_r
    carbon = mat["carbon_kgCO2e_m2_per_mm"] * t + 2.5
    cost = mat["cost_eur_m2_per_mm"] * t + 18.0
    wall_thickness = 150 + t + 15
    feasible = wall_thickness <= MAX_WALL_THICKNESS
    return {"u_value_W_m2K":u_value, "carbon_kgCO2e_m2":carbon,
            "cost_eur_m2":cost, "wall_thickness_mm":wall_thickness,
            "feasible":feasible}

def random_individual(n_materials):
    return {"material_idx":random.randrange(n_materials),
            "thickness_mm":random.randrange(MIN_THICKNESS, MAX_THICKNESS+1, THICKNESS_STEP)}

def dominates(a,b):
    if not a["feasible"]: return False
    if not b["feasible"]: return True
    keys=("u_value_W_m2K","carbon_kgCO2e_m2","cost_eur_m2")
    return all(a[k] <= b[k] for k in keys) and any(a[k] < b[k] for k in keys)

def fast_non_dominated_sort(pop):
    fronts=[[]]
    for p in pop:
        p["dominated_count"]=0; p["dominates_list"]=[]
        for q in pop:
            if p is q: continue
            if dominates(p["obj"],q["obj"]): p["dominates_list"].append(q)
            elif dominates(q["obj"],p["obj"]): p["dominated_count"]+=1
        if p["dominated_count"]==0:
            p["rank"]=0; fronts[0].append(p)
    i=0
    while i<len(fronts) and fronts[i]:
        nxt=[]
        for p in fronts[i]:
            for q in p["dominates_list"]:
                q["dominated_count"]-=1
                if q["dominated_count"]==0:
                    q["rank"]=i+1; nxt.append(q)
        if nxt: fronts.append(nxt)
        i+=1
    return fronts

def crowding_distance(front):
    for p in front: p["crowding"]=0.0
    if len(front)<=2:
        for p in front: p["crowding"]=float("inf")
        return
    keys=("u_value_W_m2K","carbon_kgCO2e_m2","cost_eur_m2")
    for key in keys:
        ordered=sorted(front,key=lambda x:x["obj"][key])
        ordered[0]["crowding"]=ordered[-1]["crowding"]=float("inf")
        lo,hi=ordered[0]["obj"][key],ordered[-1]["obj"][key]
        if hi==lo: continue
        for i in range(1,len(ordered)-1):
            if ordered[i]["crowding"] != float("inf"):
                ordered[i]["crowding"] += (ordered[i+1]["obj"][key]-ordered[i-1]["obj"][key])/(hi-lo)

def select_next_generation(pop, size):
    fronts=fast_non_dominated_sort(pop)
    chosen=[]
    for front in fronts:
        crowding_distance(front)
        front=sorted(front,key=lambda x:x["crowding"],reverse=True)
        chosen.extend(front[:max(0,size-len(chosen))])
        if len(chosen)>=size: break
    return [dict(material_idx=x["material_idx"], thickness_mm=x["thickness_mm"], obj=x["obj"]) for x in chosen]

def tournament(pop):
    a,b=random.sample(pop,2)
    if a.get("rank",999)<b.get("rank",999): return a
    if b.get("rank",999)<a.get("rank",999): return b
    return a if a.get("crowding",0)>=b.get("crowding",0) else b

def crossover_mutate(a,b,n_materials):
    child=dict(a)
    if random.random()<0.5: child["material_idx"]=b["material_idx"]
    if random.random()<0.5: child["thickness_mm"]=b["thickness_mm"]
    if random.random()<0.25: child["material_idx"]=random.randrange(n_materials)
    if random.random()<0.35:
        child["thickness_mm"]=max(MIN_THICKNESS,min(MAX_THICKNESS,
            child["thickness_mm"]+random.choice([-30,-20,-10,10,20,30])))
    child["thickness_mm"]=int(round(child["thickness_mm"]/THICKNESS_STEP)*THICKNESS_STEP)
    return child

def main():
    random.seed(SEED)
    materials=load_catalogue()
    pop=[random_individual(len(materials)) for _ in range(POP_SIZE)]
    for ind in pop: ind["obj"]=evaluate(ind,materials)
    history=[]
    for gen in range(GENERATIONS):
        ranked=fast_non_dominated_sort(pop)
        for f in ranked: crowding_distance(f)
        offspring=[]
        while len(offspring)<POP_SIZE:
            c=crossover_mutate(tournament(pop),tournament(pop),len(materials))
            c["obj"]=evaluate(c,materials); offspring.append(c)
        pop=select_next_generation(pop+offspring,POP_SIZE)
        for ind in pop: ind["obj"]=evaluate(ind,materials)
        feasible=[x for x in pop if x["obj"]["feasible"]]
        fronts=fast_non_dominated_sort(feasible) if feasible else [[]]
        pf=fronts[0] if fronts else []
        history.append({"generation":gen+1,"population":len(pop),"feasible":len(feasible),"pareto_count":len(pf)})
    final_front=fast_non_dominated_sort([x for x in pop if x["obj"]["feasible"]])[0]
    rows=[]
    for x in final_front:
        m=materials[x["material_idx"]]
        rows.append({"material_id":m["material_id"],"material_label":m["label"],
            "thickness_mm":x["thickness_mm"],**x["obj"],
            "carbon_cost_status":m["source_status"]})
    rows.sort(key=lambda r:r["u_value_W_m2K"])
    with (OUT/"stage6_pareto_front.csv").open("w",newline="",encoding="utf-8") as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0].keys())); w.writeheader(); w.writerows(rows)
    with (OUT/"stage6_convergence.csv").open("w",newline="",encoding="utf-8") as f:
        w=csv.DictWriter(f,fieldnames=list(history[0].keys())); w.writeheader(); w.writerows(history)
    report={"stage":"Stage 6 controlled optimisation prototype",
        "algorithm":"NSGA-II-style non-dominated sorting and crowding-distance evolutionary search",
        "population":POP_SIZE,"generations":GENERATIONS,"seed":SEED,
        "pareto_solutions":len(rows),"feasible_solutions":sum(r["feasible"] for r in rows),
        "objectives":["minimise U-value","minimise illustrative embodied carbon","minimise illustrative cost"],
        "decision_variables":["insulation material archetype","insulation thickness"],
        "constraints":["wall thickness <= 300 mm","insulation thickness 40-240 mm in 10 mm increments"],
        "critical_limitations":["Catalogue carbon/cost data is synthetic and illustrative.",
        "Thermal evaluator is simplified and is NOT the production ThermalEngine.",
        "Do not use for real product selection, compliance, or design decisions."]}
    (OUT/"stage6_optimisation_report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2))
if __name__=="__main__": main()
