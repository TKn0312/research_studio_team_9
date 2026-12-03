"""
Stage 9.10 engine: Revit assembly-aware NSGA-II (file name kept for run_optimisation.py).

REBUILT 2026-11-30 for SpecSynth AI.ver2. The team's original file was never committed
to GitHub. This rebuild follows:
  - the NSGA-II in 02_Pipeline/run_stage6_1_corrected_nsga2.py (same operators/rates),
  - the call contract in 04_Integration/run_optimisation.py
        engine.main(request=..., output_dir=...) -> {"report": {...}, "solutions": [...]},
  - the field names and values of the saved Stage 9.10 results in
        04_Integration/output/result_*.json (replayed in tests/test_stage910_engine.py).

Only the Python standard library is used, so it runs on any Python 3.9+.

What it does: the architect picks ONE replaceable layer in a Revit wall. All other layers stay
fixed. Each candidate is (insulation material from the catalogue, thickness on a whole-mm grid).
U-value is the exact 1-D layer-resistance sum (Rsi 0.13 + Rse 0.04). Carbon and cost come from
the synthetic illustrative catalogue. They are not EPD or market data.
"""
from __future__ import annotations

import csv
import json
import math
import random
from pathlib import Path

R_INTERNAL = 0.13
R_EXTERNAL = 0.04

# Stage 6.1 illustrative carbon/cost model (per-mm factor * thickness + base).
CARBON_BASE_KGCO2E_M2 = 2.5
COST_BASE_EUR_M2 = 18.0

# Stage 6.1 variation operators.
MATERIAL_MUTATION_RATE = 0.22
THICKNESS_MUTATION_RATE = 0.35

ENGINE_DIR = Path(__file__).resolve().parent
RESEARCH_ROOT = ENGINE_DIR.parent
CATALOGUE_PATH = RESEARCH_ROOT / "01_Input_Data" / "illustrative_material_catalogue.json"

OBJECTIVE_METRICS = {
    "minimise_u_value": "u_value_W_m2K",
    "minimise_carbon": "carbon_kgCO2e_m2",
    "minimise_cost": "cost_eur_m2",
}
ALL_METRICS = ["u_value_W_m2K", "carbon_kgCO2e_m2", "cost_eur_m2"]
DEFAULT_WEIGHTS = {"minimise_u_value": 0.5, "minimise_carbon": 0.3, "minimise_cost": 0.2}

LIMITATIONS = [
    "Thermal U-values are calculated from 1-D layer resistances and default wall surface "
    "resistances (Rsi=0.13, Rse=0.04).",
    "Carbon and cost values remain synthetic and illustrative; they are not verified EPD or market data.",
    "Candidate insulation materials are synthetic illustrative catalogue archetypes, not verified products.",
    "Only the architect-selected replaceable layer_order is replaced; all other Revit layers remain fixed.",
    "Not for design decisions, compliance or procurement.",
]


# ---------------------------------------------------------------- problem set-up

def load_catalogue(path: Path = CATALOGUE_PATH) -> list[dict]:
    materials = json.loads(Path(path).read_text(encoding="utf-8"))
    required = ("material_id", "label", "lambda_W_mK", "carbon_kgCO2e_m2_per_mm",
                "cost_eur_m2_per_mm", "source_status")
    usable = []
    for m in materials:
        if any(k not in m for k in required):
            continue  # Incomplete records are never optimised (no values are filled in).
        lam = m["lambda_W_mK"]
        if not isinstance(lam, (int, float)) or not math.isfinite(lam) or lam <= 0:
            continue
        usable.append(m)
    if not usable:
        raise ValueError(f"No complete candidate materials in catalogue: {path}")
    return usable


class AssemblyProblem:
    """Fixed Revit layers + one replaceable insulation layer on a discrete thickness grid."""

    def __init__(self, request: dict, materials: list[dict]):
        baseline = request["baseline_assembly"]
        constraints = request["optimisation"]["constraints"]
        self.materials = materials
        self.replaceable_order = int(baseline["replaceable_layer_order"])

        layers = sorted(baseline["layers"], key=lambda x: int(x.get("layer_order", 0)))
        self.replaced_layer = next(x for x in layers if int(x["layer_order"]) == self.replaceable_order)
        self.fixed_layers = [x for x in layers if int(x["layer_order"]) != self.replaceable_order]
        self.fixed_thickness_mm = sum(float(x["thickness_mm"]) for x in self.fixed_layers)
        self.fixed_resistance = sum(
            (float(x["thickness_mm"]) / 1000.0) / float(x["thermal_conductivity_w_mk"])
            for x in self.fixed_layers
            if x.get("thermal_resistance_excluded") is not True  # user-excluded: R = 0 (conservative)
        )

        self.max_wall = float(constraints["maximum_wall_thickness_mm"])
        self.min_ins = int(round(float(constraints["minimum_insulation_thickness_mm"])))
        self.max_ins = int(round(float(constraints["maximum_insulation_thickness_mm"])))
        self.step = int(round(float(constraints["thickness_step_mm"])))

        lowest_wall = self.fixed_thickness_mm + self.min_ins
        if lowest_wall > self.max_wall + 1e-9:
            raise ValueError(
                "Infeasible wall-thickness constraint: fixed Revit layers total "
                f"{self.fixed_thickness_mm:.2f} mm + minimum insulation {self.min_ins:.2f} mm = "
                f"{lowest_wall:.2f} mm, which exceeds maximum wall thickness {self.max_wall:.2f} mm. "
                f"Increase the maximum wall thickness to at least {lowest_wall:.2f} mm "
                "or reduce the minimum insulation thickness."
            )

        room = self.max_wall - self.fixed_thickness_mm
        steps = int(math.floor((room - self.min_ins) / self.step + 1e-9))
        self.effective_max = min(self.max_ins, self.min_ins + steps * self.step)
        self.thicknesses = list(range(self.min_ins, self.effective_max + 1, self.step))

        objectives = request["optimisation"]["objectives"]
        unknown = [o for o in objectives if o not in OBJECTIVE_METRICS]
        if unknown:
            raise ValueError(f"Unsupported objectives: {unknown}")
        self.objectives = list(dict.fromkeys(objectives))
        self.metrics = [OBJECTIVE_METRICS[o] for o in self.objectives]

        self._cache: dict[tuple, dict] = {}

    def keys(self) -> list[tuple[int, int]]:
        return [(mi, t) for mi in range(len(self.materials)) for t in self.thicknesses]

    def evaluate(self, key: tuple[int, int]) -> dict:
        if key in self._cache:
            return self._cache[key]
        mi, t = key
        m = self.materials[mi]
        r_candidate = (t / 1000.0) / float(m["lambda_W_mK"])
        r_total = R_INTERNAL + self.fixed_resistance + r_candidate + R_EXTERNAL
        wall = self.fixed_thickness_mm + t
        obj = {
            "u_value_W_m2K": 1.0 / r_total,
            "carbon_kgCO2e_m2": m["carbon_kgCO2e_m2_per_mm"] * t + CARBON_BASE_KGCO2E_M2,
            "cost_eur_m2": m["cost_eur_m2_per_mm"] * t + COST_BASE_EUR_M2,
            "wall_thickness_mm": wall,
            "feasible": wall <= self.max_wall + 1e-9,
            "r_candidate": r_candidate,
            "r_total": r_total,
        }
        self._cache[key] = obj
        return obj

    def dominates(self, a: dict, b: dict) -> bool:
        if a["feasible"] and not b["feasible"]:
            return True
        if not a["feasible"]:
            return False
        ks = self.metrics
        return all(a[k] <= b[k] for k in ks) and any(a[k] < b[k] for k in ks)


# ---------------------------------------------------------------- NSGA-II (as Stage 6.1)

def fast_sort(problem: AssemblyProblem, pop: list[dict]) -> list[list[dict]]:
    fronts: list[list[dict]] = [[]]
    for p in pop:
        p["dominated_count"] = 0
        p["dominates_list"] = []
        for q in pop:
            if p is q:
                continue
            if problem.dominates(p["obj"], q["obj"]):
                p["dominates_list"].append(q)
            elif problem.dominates(q["obj"], p["obj"]):
                p["dominated_count"] += 1
        if p["dominated_count"] == 0:
            p["rank"] = 0
            fronts[0].append(p)
    i = 0
    while i < len(fronts) and fronts[i]:
        nxt = []
        for p in fronts[i]:
            for q in p["dominates_list"]:
                q["dominated_count"] -= 1
                if q["dominated_count"] == 0:
                    q["rank"] = i + 1
                    nxt.append(q)
        if nxt:
            fronts.append(nxt)
        i += 1
    return fronts


def crowding(problem: AssemblyProblem, front: list[dict]) -> None:
    for p in front:
        p["crowding"] = 0.0
    if len(front) <= 2:
        for p in front:
            p["crowding"] = float("inf")
        return
    for k in problem.metrics:
        ordered = sorted(front, key=lambda x: x["obj"][k])
        ordered[0]["crowding"] = ordered[-1]["crowding"] = float("inf")
        lo, hi = ordered[0]["obj"][k], ordered[-1]["obj"][k]
        if hi == lo:
            continue
        for i in range(1, len(ordered) - 1):
            if ordered[i]["crowding"] != float("inf"):
                ordered[i]["crowding"] += (ordered[i + 1]["obj"][k] - ordered[i - 1]["obj"][k]) / (hi - lo)


def rank_and_crowd(problem, pop):
    fronts = fast_sort(problem, pop)
    for f in fronts:
        crowding(problem, f)
    return fronts


def tournament(rng, pop):
    a, b = rng.sample(pop, 2)
    if a["rank"] < b["rank"]:
        return a
    if b["rank"] < a["rank"]:
        return b
    return a if a["crowding"] >= b["crowding"] else b


def make_child(rng, problem, a, b):
    mi = a["key"][0] if rng.random() < 0.5 else b["key"][0]
    t = a["key"][1] if rng.random() < 0.5 else b["key"][1]
    if rng.random() < MATERIAL_MUTATION_RATE:
        mi = rng.randrange(len(problem.materials))
    if rng.random() < THICKNESS_MUTATION_RATE:
        t = rng.choice(problem.thicknesses)
    return {"key": (mi, t), "obj": problem.evaluate((mi, t))}


def select_next(rng, problem, candidates, n):
    unique = {}
    for ind in candidates:
        unique[ind["key"]] = ind
    candidates = list(unique.values())
    existing = {x["key"] for x in candidates}
    remaining = [k for k in problem.keys() if k not in existing]
    rng.shuffle(remaining)
    while len(candidates) < n and remaining:
        k = remaining.pop()
        candidates.append({"key": k, "obj": problem.evaluate(k)})
    fronts = rank_and_crowd(problem, candidates)
    chosen = []
    for f in fronts:
        f = sorted(f, key=lambda x: x["crowding"], reverse=True)
        chosen.extend(f[: min(len(f), n - len(chosen))])
        if len(chosen) >= n:
            break
    return [{"key": x["key"], "obj": x["obj"]} for x in chosen]


def pareto_keys(problem, pop) -> set:
    feasible = [x for x in pop if x["obj"]["feasible"]]
    if not feasible:
        return set()
    return {x["key"] for x in fast_sort(problem, feasible)[0]}


def run_nsga2(problem, population, generations, seed):
    rng = random.Random(seed)
    feasible_keys = [k for k in problem.keys() if problem.evaluate(k)["feasible"]]
    pop = [{"key": k, "obj": problem.evaluate(k)} for k in rng.sample(feasible_keys, population)]
    history = []
    for gen in range(1, generations + 1):
        rank_and_crowd(problem, pop)
        offspring = []
        while len(offspring) < population:
            offspring.append(make_child(rng, problem, tournament(rng, pop), tournament(rng, pop)))
        pop = select_next(rng, problem, pop + offspring, population)
        front = rank_and_crowd(problem, pop)[0]
        history.append({
            "generation": gen,
            "population": len(pop),
            "unique_candidates": len({x["key"] for x in pop}),
            "feasible_candidates": sum(x["obj"]["feasible"] for x in pop),
            "pareto_count": len(front),
            **{f"best_{m}": min(x["obj"][m] for x in pop) for m in ALL_METRICS},
        })
    return pop, history


# ---------------------------------------------------------------- results

def priority_weights(request, problem) -> dict:
    given = (request.get("optimisation") or {}).get("priority_weights") or {}
    weights = {}
    for objective in problem.objectives:
        value = given.get(objective, DEFAULT_WEIGHTS[objective])
        if not isinstance(value, (int, float)) or not math.isfinite(float(value)) or value < 0:
            raise ValueError(f"Priority weight for {objective} must be a finite number >= 0.")
        weights[OBJECTIVE_METRICS[objective]] = float(value)
    return weights


def build_solution(problem, key, weights):
    mi, t = key
    m = problem.materials[mi]
    o = problem.evaluate(key)
    return {
        "material_id": m["material_id"],
        "material_label": m["label"],
        "thickness_mm": t,
        "u_value_W_m2K": o["u_value_W_m2K"],
        "carbon_kgCO2e_m2": o["carbon_kgCO2e_m2"],
        "cost_eur_m2": o["cost_eur_m2"],
        "wall_thickness_mm": o["wall_thickness_mm"],
        "feasible": o["feasible"],
        "model_out_of_domain": False,  # exact calculation: no ML model domain applies
        "out_of_domain_features": "",
        "thermal_method": "layer_resistance_calculation",
        "fixed_layer_resistance_m2k_w": problem.fixed_resistance,
        "candidate_insulation_resistance_m2k_w": o["r_candidate"],
        "total_resistance_m2k_w": o["r_total"],
        "insulation_lambda_w_mk": m["lambda_W_mK"],
        "optimised_layer_name": problem.replaced_layer["material_name"],
        "replaceable_layer_order": problem.replaceable_order,
        "carbon_cost_status": m["source_status"],
    }


def rank_by_priority(solutions, weights):
    """Weights only rank the Pareto set (decision support); they never merge the objectives."""
    total = sum(weights.values())
    norm = {k: (v / total if total > 0 else 1.0 / len(weights)) for k, v in weights.items()}
    lo = {k: min(s[k] for s in solutions) for k in weights}
    hi = {k: max(s[k] for s in solutions) for k in weights}
    for s in solutions:
        comps = {k: ((s[k] - lo[k]) / (hi[k] - lo[k]) if hi[k] > lo[k] else 0.0) for k in weights}
        s["priority_score"] = sum(norm[k] * comps[k] for k in weights)
        s["priority_components"] = comps
    solutions.sort(key=lambda s: (s["priority_score"], s["u_value_W_m2K"], s["carbon_kgCO2e_m2"],
                                  s["cost_eur_m2"], s["material_id"], s["thickness_mm"]))
    for i, s in enumerate(solutions, 1):
        s["priority_rank"] = i
        s["pareto_rank"] = 1
    return solutions


def write_outputs(output_dir, report, solutions, history):
    if output_dir is None:
        return
    out = Path(output_dir)
    out.mkdir(parents=True, exist_ok=True)
    (out / "stage910_last_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    for name, rows in (("stage910_last_pareto_front.csv", solutions), ("stage910_last_convergence.csv", history)):
        if not rows:
            continue
        flat = [{k: (json.dumps(v) if isinstance(v, dict) else v) for k, v in r.items()} for r in rows]
        with (out / name).open("w", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=list(flat[0].keys()))
            w.writeheader()
            w.writerows(flat)


def main(request: dict | None = None, output_dir=None, catalogue_path: Path = CATALOGUE_PATH) -> dict:
    if request is None:
        raise SystemExit("Run through 04_Integration/run_optimisation.py --request <json> --result <json>.")

    materials = load_catalogue(catalogue_path)
    problem = AssemblyProblem(request, materials)
    weights = priority_weights(request, problem)

    algorithm = request["optimisation"].get("algorithm") or {}
    requested_population = int(algorithm.get("population_size", 40))
    generations = int(algorithm.get("generations", 60))
    seed = int(algorithm.get("random_seed", 42))
    if requested_population < 2 or generations < 1:
        raise ValueError("population_size must be >= 2 and generations must be >= 1.")

    all_keys = problem.keys()
    feasible_keys = [k for k in all_keys if problem.evaluate(k)["feasible"]]
    population = min(requested_population, len(feasible_keys))
    if population < 2:
        raise ValueError("The constraints leave fewer than 2 feasible candidates; widen the thickness range.")

    pop, history = run_nsga2(problem, population, generations, seed)
    nsga_front = pareto_keys(problem, pop)
    reference_front = pareto_keys(problem, [{"key": k, "obj": problem.evaluate(k)} for k in feasible_keys])
    matches = nsga_front == reference_front

    solutions = rank_by_priority([build_solution(problem, k, weights) for k in reference_front], weights)

    report = {
        "stage": "Stage 9.10 — Revit assembly-aware NSGA-II",
        "algorithm": "NSGA-II with rank/crowding tournament selection, elitist environmental selection "
                     "and duplicate-free population",
        "population": population,
        "requested_population": requested_population,
        "generations": generations,
        "seed": seed,
        "decision_space_combinations": len(all_keys),
        "feasible_decision_space_combinations": len(feasible_keys),
        "final_population_unique": len({x["key"] for x in pop}),
        "nsga_pareto_unique_solutions": len(nsga_front),
        "exhaustive_reference_pareto_solutions": len(reference_front),
        "nsga_front_coverage_of_exhaustive_reference":
            len(nsga_front & reference_front) / len(reference_front) if reference_front else None,
        "nsga_front_matches_exhaustive_reference": matches,
        "returned_pareto_source": "exhaustive_reference_verified" if matches else "exhaustive_reference",
        "priority_weights": weights,
        "constraint": f"fixed Revit layers ({problem.fixed_thickness_mm:.3f} mm) + candidate insulation "
                      f"<= {problem.max_wall:g} mm",
        "selected_objectives": problem.objectives,
        "objectives_optimised": problem.objectives,
        "metrics_reported": ALL_METRICS,
        "thermal_evaluator": "exact_layer_resistance_calculation",
        "baseline_assembly_id": request["baseline_assembly"].get("assembly_id"),
        "baseline_assembly_name": request["baseline_assembly"].get("assembly_name"),
        "optimised_layer": problem.replaced_layer["material_name"],
        "replaceable_layer_order": problem.replaceable_order,
        "fixed_layer_thickness_mm": problem.fixed_thickness_mm,
        "requested_max_insulation_thickness_mm": request["optimisation"]["constraints"]["maximum_insulation_thickness_mm"],
        "effective_max_insulation_thickness_mm": problem.effective_max,
        "fixed_revit_layers": [x["material_name"] for x in problem.fixed_layers],
        "excluded_layers_r_zero": [x["material_name"] for x in problem.fixed_layers
                                   if x.get("thermal_resistance_excluded") is True],
        "candidate_material_catalogue_status": "synthetic_illustrative"
            if all(m["source_status"] == "synthetic_illustrative" for m in materials) else "mixed",
        "carbon_cost_data_status": "synthetic_illustrative"
            if all(m["source_status"] == "synthetic_illustrative" for m in materials) else "mixed",
        "out_of_domain_candidate_count": 0,
        "engine_build": "rebuilt_2026-11-30_from_stage6_1_and_saved_stage910_results",
        "limitations": LIMITATIONS,
    }
    write_outputs(output_dir, report, solutions, history)
    return {"report": report, "solutions": solutions}


if __name__ == "__main__":
    main()
