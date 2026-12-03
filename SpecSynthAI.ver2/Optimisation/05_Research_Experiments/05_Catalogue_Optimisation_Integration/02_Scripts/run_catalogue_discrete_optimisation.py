"""Catalogue-backed discrete variant optimisation (execution mode catalogue_discrete_variants_v1).

Rebuilt 2026-12-02 for SpecSynth AI.ver2 from the team's contract in GitHub:
  * 01_Input_Data/{thermal,carbon,cost}_candidates.json  (candidate pools)
  * 03_Tests/test_catalogue_engine.py                     (behaviour the engine must have)
  * 03_Output/revit_runs/request_/result_SSAI-CAT-*.json  (14 real runs from Revit, used as golden outputs)
The original script was never pushed to GitHub.

What it does
------------
The Revit wall keeps every layer except the one the user marks as replaceable. Each catalogue
insulation variant is tried in that position at its *declared* thickness (thickness is not a free
variable). U = 1 / (Rsi + R_fixed_layers + R_variant_declared + Rse). Variants outside the
thickness constraints are excluded. The non-dominated set over the selected objectives
(U-value, A1-A3 GWP per m2, price per m2) is found exactly, because the set is finite.

No value is fabricated: a fixed layer without thickness or conductivity stops the run, and
carbon or cost objectives only use variants that carry that evidence.

Usage
-----
python run_catalogue_discrete_optimisation.py --request request.json --result result.json
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path

MODE = "catalogue_discrete_variants_v1"
SCHEMA_VERSION = "1.0.0"
R_INTERNAL = 0.13
R_EXTERNAL = 0.04
EXCLUSION_SAMPLE_LIMIT = 100
PARETO_METHOD = "exhaustive_exact_non_dominated_filter"
THERMAL_EVALUATOR = "1D layer resistance: Rsi + fixed Revit layers + declared variant R + Rse"
BASELINE_SOURCE = "baseline_assembly.u_value_w_m2k"

HERE = Path(__file__).resolve().parent
DEFAULT_DATA_DIR = HERE.parent / "01_Input_Data"

POOL_FILES = {
    "thermal": "thermal_candidates.json",
    "carbon": "carbon_candidates.json",
    "cost": "cost_candidates.json",
}
SUPPORTED_OBJECTIVES = ("minimise_u_value", "minimise_carbon", "minimise_cost")


def _positive_number(value) -> bool:
    return (isinstance(value, (int, float)) and not isinstance(value, bool)
            and math.isfinite(float(value)) and float(value) > 0)


def _load_pool(data_dir: Path, name: str) -> dict:
    path = Path(data_dir) / POOL_FILES[name]
    if not path.is_file():
        raise FileNotFoundError(f"Candidate pool not found: {path}")
    return json.loads(path.read_text(encoding="utf-8"))


def select_pool(objectives: list[str], data_dir: Path) -> tuple[list[dict], dict, str]:
    """Thermal-only uses every thermally eligible variant; a carbon or cost objective restricts the
    pool to variants with that evidence. Carbon + cost needs variants that have both."""
    wants_carbon = "minimise_carbon" in objectives
    wants_cost = "minimise_cost" in objectives
    if wants_carbon and wants_cost:
        carbon = _load_pool(data_dir, "carbon")
        cost = _load_pool(data_dir, "cost")
        cost_ids = {c["variant_id"] for c in cost["candidates"]}
        both = [c for c in carbon["candidates"] if c["variant_id"] in cost_ids]
        if not both:
            raise ValueError(
                "The catalogue has zero insulation variants with both evidenced carbon (A1-A3 GWP per m2) "
                "and evidenced cost (price per m2). Select carbon or cost, not both.")
        return both, carbon, "carbon_candidates.json + cost_candidates.json"
    name = "carbon" if wants_carbon else "cost" if wants_cost else "thermal"
    pool = _load_pool(data_dir, name)
    return list(pool["candidates"]), pool, POOL_FILES[name]


def _validate(request: dict) -> tuple[dict, list[dict], dict, list[str], dict]:
    if not isinstance(request, dict):
        raise ValueError("Request must be a JSON object.")
    mode = (request.get("execution") or {}).get("mode")
    if mode != MODE:
        raise ValueError(f"Only execution mode {MODE!r} is supported (got {mode!r}).")

    baseline = request.get("baseline_assembly")
    if not isinstance(baseline, dict):
        raise ValueError("baseline_assembly is required.")
    layers = baseline.get("layers")
    if not isinstance(layers, list) or not layers:
        raise ValueError("baseline_assembly.layers must contain the Revit wall layers.")

    order = baseline.get("replaceable_layer_order")
    if not isinstance(order, int) or isinstance(order, bool):
        raise ValueError("baseline_assembly.replaceable_layer_order is required; select the replaceable layer in Revit.")
    orders = [layer.get("layer_order") for layer in layers]
    if len(set(orders)) != len(orders) or orders.count(order) != 1:
        raise ValueError("replaceable_layer_order must match exactly one existing layer_order.")

    replaced = next(layer for layer in layers if layer.get("layer_order") == order)
    fixed = [layer for layer in layers if layer.get("layer_order") != order]
    for layer in fixed:
        name = layer.get("material_name") or f"layer {layer.get('layer_order')}"
        if not _positive_number(layer.get("thickness_mm")):
            raise ValueError(f"Fixed layer '{name}' has no valid thickness_mm. No value will be fabricated.")
        if layer.get("thermal_resistance_excluded") is True:
            continue  # user-excluded: thickness counts, resistance is 0 (conservative)
        if not _positive_number(layer.get("thermal_conductivity_w_mk")):
            raise ValueError(
                f"Fixed layer '{name}' has no valid thermal conductivity. No value will be fabricated; "
                "assign a verified thermal asset to this Revit material.")

    optimisation = request.get("optimisation") or {}
    objectives = optimisation.get("objectives")
    if not isinstance(objectives, list) or not objectives:
        raise ValueError("At least one optimisation objective is required.")
    unknown = [o for o in objectives if o not in SUPPORTED_OBJECTIVES]
    if unknown:
        raise ValueError(f"Unsupported objectives: {unknown}. Supported: {list(SUPPORTED_OBJECTIVES)}.")
    if "minimise_u_value" not in objectives:
        raise ValueError("minimise_u_value must be selected: candidates are ranked against the wall's thermal performance.")

    constraints = optimisation.get("constraints") or {}
    for key in ("maximum_wall_thickness_mm", "minimum_insulation_thickness_mm", "maximum_insulation_thickness_mm"):
        if not _positive_number(constraints.get(key)):
            raise ValueError(f"Constraint {key} must be a finite positive number.")
    if constraints["maximum_insulation_thickness_mm"] < constraints["minimum_insulation_thickness_mm"]:
        raise ValueError("Maximum insulation thickness must be greater than or equal to minimum insulation thickness.")
    return baseline, fixed, replaced, objectives, constraints


def _dominates(a: tuple, b: tuple) -> bool:
    return all(x <= y for x, y in zip(a, b)) and any(x < y for x, y in zip(a, b))


def _objective_vector(item: dict, objectives: list[str]) -> tuple:
    keys = {"minimise_u_value": "u_value_w_m2k",
            "minimise_carbon": "gwp_a1_a3_kgco2e_per_m2",
            "minimise_cost": "price_per_m2"}
    return tuple(float(item[keys[o]]) for o in objectives)


def evaluate(request: dict, data_dir: Path = DEFAULT_DATA_DIR) -> dict:
    """Evaluate every catalogue variant in the replaceable layer. Raises ValueError on invalid input."""
    baseline, fixed, replaced, objectives, constraints = _validate(request)
    candidates, pool, candidate_file = select_pool(objectives, Path(data_dir))

    fixed_resistance = sum(float(l["thickness_mm"]) / 1000.0 / float(l["thermal_conductivity_w_mk"])
                           for l in fixed if l.get("thermal_resistance_excluded") is not True)
    excluded_layers = [l.get("material_name") for l in fixed if l.get("thermal_resistance_excluded") is True]
    fixed_thickness = sum(float(l["thickness_mm"]) for l in fixed)

    baseline_u = baseline.get("u_value_w_m2k")
    has_baseline = _positive_number(baseline_u)
    baseline_u = float(baseline_u) if has_baseline else None

    min_t = float(constraints["minimum_insulation_thickness_mm"])
    max_t = float(constraints["maximum_insulation_thickness_mm"])
    max_wall = float(constraints["maximum_wall_thickness_mm"])

    evaluated: list[dict] = []
    exclusions: list[dict] = []
    for c in candidates:
        thickness = c.get("declared_variant_thickness_mm")
        r_variant = c.get("thermal_resistance_m2K_W")
        if not _positive_number(thickness):
            exclusions.append({"variant_id": c["variant_id"], "reason": "missing_declared_thickness"})
            continue
        if not _positive_number(r_variant):
            exclusions.append({"variant_id": c["variant_id"], "reason": "missing_declared_thermal_resistance"})
            continue
        thickness = float(thickness)
        if thickness < min_t:
            exclusions.append({"variant_id": c["variant_id"], "reason": "below_minimum_declared_thickness"})
            continue
        if thickness > max_t:
            exclusions.append({"variant_id": c["variant_id"], "reason": "above_maximum_declared_thickness"})
            continue
        wall = fixed_thickness + thickness
        if wall > max_wall:
            exclusions.append({"variant_id": c["variant_id"], "reason": "maximum_wall_thickness_exceeded"})
            continue

        total_r = R_INTERNAL + fixed_resistance + float(r_variant) + R_EXTERNAL
        u = 1.0 / total_r
        item = {
            "candidate_id": c["candidate_id"],
            "product_id": c["product_id"],
            "variant_id": c["variant_id"],
            "variant_name": c["variant_name"],
            "thickness_mm": thickness,
            "wall_thickness_mm": wall,
            "thermal_conductivity_w_mk": c.get("thermal_conductivity_W_mK"),
            "candidate_thermal_resistance_m2k_w": r_variant,
            "total_resistance_m2k_w": total_r,
            "u_value_w_m2k": u,
            "gwp_a1_a3_kgco2e_per_m2": c.get("gwp_a1_a3_kgco2e_per_m2"),
            "price_per_m2": c.get("price_per_m2"),
            "price_currency": c.get("price_currency"),
        }
        if has_baseline:
            item["baseline_comparison"] = {
                "baseline_u_value_w_m2k": baseline_u,
                "candidate_u_value_w_m2k": u,
                "u_value_delta_w_m2k": u - baseline_u,
                "u_value_improvement_percent": (baseline_u - u) / baseline_u * 100.0,
                "improves_baseline_thermal_performance": u < baseline_u,
                "baseline_u_value_source": BASELINE_SOURCE,
            }
        item["carbon"] = {
            "gwp_a1_a3_kgco2e_per_m2": c.get("gwp_a1_a3_kgco2e_per_m2"),
            "declared_unit": c.get("gwp_declared_unit"),
            "evidence_id": c.get("gwp_evidence_id"),
        }
        item["cost"] = {
            "price_per_m2": c.get("price_per_m2"),
            "currency": c.get("price_currency"),
            "price_type": c.get("price_type"),
            "price_date": c.get("price_date"),
            "market": c.get("price_market"),
            "evidence_id": c.get("price_evidence_id"),
        }
        item["provenance"] = {
            "data_status": c.get("data_status"),
            "variant_source_status": c.get("variant_source_status"),
            "source_ids": c.get("source_ids") or [],
            "qa_flags": c.get("qa_flags") or [],
            "property_provenance": c.get("property_provenance") or {},
            "record_origin": c.get("record_origin"),
            "dataset_version_added": c.get("dataset_version_added"),
        }
        # A carbon or cost objective may only use evidenced values (the pools are pre-filtered; this is a guard).
        if "minimise_carbon" in objectives and not (
                _positive_number(item["carbon"]["gwp_a1_a3_kgco2e_per_m2"]) and item["carbon"]["evidence_id"]):
            exclusions.append({"variant_id": c["variant_id"], "reason": "missing_evidenced_carbon"})
            continue
        if "minimise_cost" in objectives and not (
                _positive_number(item["cost"]["price_per_m2"]) and item["cost"]["evidence_id"]):
            exclusions.append({"variant_id": c["variant_id"], "reason": "missing_evidenced_cost"})
            continue
        evaluated.append(item)

    vectors = [_objective_vector(item, objectives) for item in evaluated]
    pareto = [item for i, item in enumerate(evaluated)
              if not any(_dominates(vectors[j], vectors[i]) for j in range(len(evaluated)) if j != i)]
    pareto.sort(key=lambda item: _objective_vector(item, objectives) + (item["variant_id"],))
    for rank, item in enumerate(pareto, start=1):
        item["pareto_rank"] = rank

    summary = {
        "candidate_count": len(candidates),
        "evaluated_variant_count": len(evaluated),
        "excluded_by_assembly_constraints": len(exclusions),
        "pareto_solution_count": len(pareto),
    }
    message = "Catalogue-backed discrete variant evaluation completed using exact finite-set Pareto filtering."
    if has_baseline:
        improving = sum(1 for item in evaluated if item["u_value_w_m2k"] < baseline_u)
        summary.update({
            "baseline_u_value_w_m2k": baseline_u,
            "baseline_u_value_source": BASELINE_SOURCE,
            "baseline_improving_variant_count": improving,
            "baseline_comparison_available": True,
        })
        message += f" {improving} of {len(evaluated)} evaluated variants improve on the existing wall U-value."
    if excluded_layers:
        message += (" Conservative: layers without verified conductivity counted as R = 0: "
                    + ", ".join(excluded_layers) + ".")
    summary["selected_objectives"] = list(objectives)
    summary["pareto_method"] = PARETO_METHOD

    assembly = {
        "assembly_id": baseline.get("assembly_id"),
        "assembly_name": baseline.get("assembly_name"),
        "replaceable_layer_order": replaced.get("layer_order"),
        "replaced_layer_material_name": replaced.get("material_name"),
        "fixed_layer_resistance_m2k_w": fixed_resistance,
        "fixed_layer_thickness_mm": fixed_thickness,
    }
    if excluded_layers:
        assembly["excluded_layers_r_zero"] = excluded_layers
    if has_baseline:
        assembly["baseline_u_value_w_m2k"] = baseline_u
        assembly["baseline_u_value_source"] = BASELINE_SOURCE

    metadata = pool.get("dataset_metadata") or {}
    provenance = {
        "thermal_evaluator": THERMAL_EVALUATOR,
        "surface_resistances_m2k_w": {"internal": R_INTERNAL, "external": R_EXTERNAL},
        "catalogue_data_used": True,
        "synthetic_carbon_or_cost_used": False,
        "declared_variant_thickness_is_free_variable": False,
    }
    if has_baseline:
        provenance["candidate_thermal_performance_compared_with_existing_baseline"] = True

    return {
        "schema_version": SCHEMA_VERSION,
        "request_id": request.get("request_id"),
        "status": "success",
        "message": message,
        "execution_mode": MODE,
        "summary": summary,
        "catalogue": {
            "dataset_name": metadata.get("dataset_name"),
            "dataset_version": metadata.get("dataset_version"),
            "candidate_file": candidate_file,
            "eligibility_policy_version": pool.get("eligibility_policy_version"),
        },
        "assembly": assembly,
        "pareto_solutions": pareto,
        "exclusion_sample": exclusions[:EXCLUSION_SAMPLE_LIMIT],
        "provenance": provenance,
    }


def failure_result(request: dict | None, message: str) -> dict:
    return {
        "schema_version": SCHEMA_VERSION,
        "request_id": (request or {}).get("request_id") if isinstance(request, dict) else None,
        "status": "failed",
        "message": message,
        "execution_mode": MODE,
        "summary": {"candidate_count": 0, "evaluated_variant_count": 0,
                    "excluded_by_assembly_constraints": 0, "pareto_solution_count": 0},
        "pareto_solutions": [],
        "exclusion_sample": [],
        "provenance": {"catalogue_data_used": False, "synthetic_carbon_or_cost_used": False},
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Catalogue discrete variant optimisation for a Revit wall.")
    parser.add_argument("--request", required=True, type=Path)
    parser.add_argument("--result", required=True, type=Path)
    parser.add_argument("--data-dir", type=Path, default=DEFAULT_DATA_DIR)
    args = parser.parse_args(argv)

    request = None
    try:
        request = json.loads(args.request.read_text(encoding="utf-8"))
        result = evaluate(request, args.data_dir)
    except Exception as exc:  # reported in the result file, which Revit reads
        result = failure_result(request, str(exc))
        print(str(exc), file=sys.stderr)

    args.result.parent.mkdir(parents=True, exist_ok=True)
    args.result.write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps({k: result.get(k) for k in ("status", "request_id", "message")}, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
