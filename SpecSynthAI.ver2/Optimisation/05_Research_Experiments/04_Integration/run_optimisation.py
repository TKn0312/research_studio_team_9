"""Stage 9.10 adapter: validate a Revit assembly request and invoke assembly-aware NSGA-II."""
from __future__ import annotations

import argparse
import importlib.util
import json
import math
import sys
from pathlib import Path

SCHEMA_VERSION = "1.1.0"
SUPPORTED_SCHEMA_VERSIONS = {"1.0.0", "1.1.0"}
R_INTERNAL = 0.13
R_EXTERNAL = 0.04
BASELINE_U_RELATIVE_TOLERANCE = 0.02
MODE = "stage9_10_revit_assembly_aware"

# Expected location:
# 05_Research_Experiments/04_Integration/run_optimisation.py
HERE = Path(__file__).resolve().parent
RESEARCH_ROOT = HERE.parent
ENGINE_PATH = RESEARCH_ROOT / "02_Pipeline" / "run_stage7_2_surrogate_nsga2.py"
OUTPUT_DIR = RESEARCH_ROOT / "03_Output"


def validate_request(path: Path) -> dict:
    req = json.loads(path.read_text(encoding="utf-8"))

    if req.get("schema_version") not in SUPPORTED_SCHEMA_VERSIONS:
        raise ValueError(f"Unsupported schema_version: {req.get('schema_version')!r}.")
    if not req.get("request_id"):
        raise ValueError("request_id is required.")
    if not (req.get("project") or {}).get("project_name"):
        raise ValueError("project.project_name is required.")

    baseline = req.get("baseline_assembly")
    if not isinstance(baseline, dict):
        raise ValueError("baseline_assembly is required for Stage 9.10.")

    layers = baseline.get("layers")
    if not isinstance(layers, list) or not layers:
        raise ValueError("baseline_assembly.layers must contain Revit layers.")

    for index, layer in enumerate(layers):
        if not isinstance(layer, dict):
            raise ValueError(f"baseline_assembly.layers[{index}] must be an object.")
        if not layer.get("material_name"):
            raise ValueError(f"Layer {index} has no material_name.")
        if (not isinstance(layer.get("thickness_mm"), (int, float))
                or not math.isfinite(float(layer["thickness_mm"]))
                or layer["thickness_mm"] <= 0):
            raise ValueError(f"Layer {index} has invalid thickness_mm.")
        conductivity = layer.get("thermal_conductivity_w_mk")
        # A layer the user chose to exclude (no verified conductivity in Revit) keeps its thickness
        # but contributes no thermal resistance: conservative, and no conductivity is fabricated.
        if layer.get("thermal_resistance_excluded") is True:
            continue
        if (not isinstance(conductivity, (int, float))
                or not math.isfinite(float(conductivity))
                or conductivity <= 0):
            raise ValueError(f"Layer {index} has missing or invalid thermal conductivity.")

    # Explicit one-based layer identity is mandatory. Do not infer from names.
    replaceable_order = baseline.get("replaceable_layer_order")
    if not isinstance(replaceable_order, int) or isinstance(replaceable_order, bool):
        raise ValueError("baseline_assembly.replaceable_layer_order is required; select the replaceable layer in Revit.")
    ordered_layers = sorted(layers, key=lambda item: int(item.get("layer_order", 0)))
    orders = [item.get("layer_order") for item in ordered_layers]
    if len(set(orders)) != len(orders) or replaceable_order not in orders:
        raise ValueError("replaceable_layer_order must match exactly one existing layer_order.")

    reconstructed_thickness = sum(float(x["thickness_mm"]) for x in ordered_layers)
    declared_thickness = baseline.get("total_thickness_mm")
    if declared_thickness is not None and abs(reconstructed_thickness - float(declared_thickness)) > 0.5:
        raise ValueError(
            f"Baseline thickness mismatch: layer sum {reconstructed_thickness:.3f} mm vs "
            f"declared {float(declared_thickness):.3f} mm."
        )

    layer_resistance = sum(
        (float(x["thickness_mm"]) / 1000.0) / float(x["thermal_conductivity_w_mk"])
        for x in ordered_layers
        if x.get("thermal_resistance_excluded") is not True
    )
    # Fixed layers only: the replaceable layer is swapped for each candidate anyway.
    excluded_layers = [x["material_name"] for x in ordered_layers
                       if x.get("thermal_resistance_excluded") is True
                       and x.get("layer_order") != replaceable_order]
    reconstructed_u = 1.0 / (R_INTERNAL + layer_resistance + R_EXTERNAL)
    declared_u = baseline.get("u_value_w_m2k")
    if (not isinstance(declared_u, (int, float)) or
            not math.isfinite(float(declared_u)) or float(declared_u) <= 0):
        raise ValueError("baseline_assembly.u_value_w_m2k must be a finite positive Revit thermal baseline.")
    relative_delta = abs(reconstructed_u - float(declared_u)) / float(declared_u)
    if relative_delta > BASELINE_U_RELATIVE_TOLERANCE:
        raise ValueError(
            "Baseline reconstruction failed: independently reconstructed U-value "
            f"{reconstructed_u:.6f} W/(m²·K) differs from Revit baseline "
            f"{float(declared_u):.6f} W/(m²·K) by {relative_delta:.2%}; "
            f"allowed tolerance is {BASELINE_U_RELATIVE_TOLERANCE:.0%}."
        )
    baseline["reconstruction"] = {
        "calculated_u_value_w_m2k": reconstructed_u,
        "declared_u_value_w_m2k": float(declared_u),
        "relative_difference": relative_delta,
        "tolerance_fraction": BASELINE_U_RELATIVE_TOLERANCE,
        "layer_thickness_sum_mm": reconstructed_thickness,
        "status": "passed",
    }
    if excluded_layers:
        baseline["reconstruction"]["excluded_layers_r_zero"] = excluded_layers

    opt = req.get("optimisation") or {}
    constraints = opt.get("constraints") or {}
    required = (
        "maximum_wall_thickness_mm",
        "minimum_insulation_thickness_mm",
        "maximum_insulation_thickness_mm",
        "thickness_step_mm",
    )
    missing = [key for key in required if key not in constraints]
    if missing:
        raise ValueError(f"Missing constraints: {missing}")

    algorithm = opt.get("algorithm") or {}
    if algorithm.get("name") != "NSGA-II":
        raise ValueError("Only NSGA-II is supported.")
    if (req.get("execution") or {}).get("mode") != MODE:
        raise ValueError(f"Only execution mode {MODE!r} is supported.")
    if not isinstance(opt.get("objectives"), list) or not opt["objectives"]:
        raise ValueError("At least one optimisation objective is required.")

    # The current search engine uses a discrete millimetre grid.
    for key in required:
        value = constraints[key]
        if not isinstance(value, (int, float)) or not math.isfinite(float(value)) or value <= 0:
            raise ValueError(f"Constraint {key} must be a finite positive number.")
    if any(abs(float(constraints[key]) - round(float(constraints[key]))) > 1e-9
           for key in ("minimum_insulation_thickness_mm", "maximum_insulation_thickness_mm", "thickness_step_mm")):
        raise ValueError("Insulation minimum, maximum and step must be whole millimetres for the current discrete search grid.")
    if constraints["maximum_insulation_thickness_mm"] < constraints["minimum_insulation_thickness_mm"]:
        raise ValueError("Maximum insulation thickness must be greater than or equal to minimum insulation thickness.")
    if constraints["maximum_wall_thickness_mm"] <= 0:
        raise ValueError("Maximum wall thickness must be positive.")

    return req


def load_engine():
    if not ENGINE_PATH.is_file():
        raise FileNotFoundError(f"Stage 9.10 engine not found: {ENGINE_PATH}")

    spec = importlib.util.spec_from_file_location("stage910_assembly_engine", ENGINE_PATH)
    if spec is None or spec.loader is None:
        raise ImportError(f"Could not create an import loader for: {ENGINE_PATH}")

    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def main() -> int:
    parser = argparse.ArgumentParser(
        description="Run Stage 9.10 Revit assembly-aware multi-objective optimisation."
    )
    parser.add_argument("--request", required=True, type=Path)
    parser.add_argument("--result", required=True, type=Path)
    args = parser.parse_args()

    request = None
    engine_invoked = False

    try:
        request = validate_request(args.request)
        engine = load_engine()

        engine_invoked = True
        engine_output = engine.main(request=request, output_dir=OUTPUT_DIR)

        report = engine_output["report"]
        solutions = engine_output["solutions"]

        # Hard constraints are checked again at the adapter boundary.
        constraints = request["optimisation"]["constraints"]
        max_wall = float(constraints["maximum_wall_thickness_mm"])
        min_ins = float(constraints["minimum_insulation_thickness_mm"])
        max_ins = float(constraints["maximum_insulation_thickness_mm"])
        step = float(constraints["thickness_step_mm"])
        selected_order = int(request["baseline_assembly"]["replaceable_layer_order"])
        for index, solution in enumerate(solutions):
            thickness = float(solution.get("thickness_mm", -1))
            wall_thickness = float(solution.get("wall_thickness_mm", float("inf")))
            if solution.get("feasible") is not True:
                raise ValueError(f"Returned solution {index} is not marked feasible.")
            if thickness < min_ins - 1e-9 or thickness > max_ins + 1e-9:
                raise ValueError(f"Returned solution {index} violates insulation thickness bounds.")
            if wall_thickness > max_wall + 1e-9:
                raise ValueError(f"Returned solution {index} violates maximum wall thickness.")
            if step > 0 and abs((thickness - min_ins) / step - round((thickness - min_ins) / step)) > 1e-7:
                raise ValueError(f"Returned solution {index} violates the requested thickness increment.")
            if int(solution.get("replaceable_layer_order", selected_order)) != selected_order:
                raise ValueError(f"Returned solution {index} reports a different replaceable layer.")

        result = {
            "schema_version": SCHEMA_VERSION,
            "request_id": request["request_id"],
            "status": "success",
            "message": "Stage 9.10 Revit assembly-aware NSGA-II completed." + (
                " Conservative: layers without verified conductivity counted as R = 0: "
                + ", ".join(request["baseline_assembly"]["reconstruction"]["excluded_layers_r_zero"]) + "."
                if request["baseline_assembly"]["reconstruction"].get("excluded_layers_r_zero") else ""),
            "summary": {
                "candidate_count": report["feasible_decision_space_combinations"],
                "pareto_solution_count": len(solutions),
                "priority_ranked": all("priority_rank" in item for item in solutions),
                "exhaustive_reference_pareto_count": report[
                    "exhaustive_reference_pareto_solutions"
                ],
                "matches_exhaustive_reference": report[
                    "nsga_front_matches_exhaustive_reference"
                ],
                "thermal_evaluator": report["thermal_evaluator"],
                "baseline_reconstruction": request["baseline_assembly"]["reconstruction"],
                "hard_constraints_validated": True,
                "priority_ranking_applied": all("priority_rank" in item for item in solutions),
                "replaceable_layer_order": selected_order,
            },
            "solutions": solutions,
            "provenance": {
                "thermal_evaluator": report["thermal_evaluator"],
                "optimisation_algorithm": "NSGA-II",
                "candidate_material_catalogue_status": report[
                    "candidate_material_catalogue_status"
                ],
                "carbon_cost_data_status": report.get(
                    "carbon_cost_data_status", "synthetic_illustrative"
                ),
                "execution_mode": MODE,
                "engine_invoked": True,
                "stage910_report": report,
                "baseline_reconstruction": request["baseline_assembly"]["reconstruction"],
                "hard_constraints_validated": True,
            },
        }

        args.result.parent.mkdir(parents=True, exist_ok=True)
        args.result.write_text(json.dumps(result, indent=2), encoding="utf-8")

        print(json.dumps({
            "status": result["status"],
            "request_id": result["request_id"],
            "candidate_count": result["summary"]["candidate_count"],
            "pareto_solution_count": len(solutions),
                "priority_ranked": all("priority_rank" in item for item in solutions),
            "matches_exhaustive_reference": result["summary"][
                "matches_exhaustive_reference"
            ],
            "execution_mode": MODE,
            "thermal_evaluator": report["thermal_evaluator"],
            "result": str(args.result),
        }))
        return 0

    except Exception as exc:
        result = {
            "schema_version": SCHEMA_VERSION,
            "request_id": request.get("request_id") if request else None,
            "status": "failed",
            "message": str(exc),
            "summary": {"candidate_count": 0, "pareto_solution_count": 0},
            "solutions": [],
            "provenance": {
                "execution_mode": MODE,
                "engine_invoked": engine_invoked,
            },
        }
        args.result.parent.mkdir(parents=True, exist_ok=True)
        args.result.write_text(json.dumps(result, indent=2), encoding="utf-8")
        print(str(exc), file=sys.stderr)
        return 0


if __name__ == "__main__":
    raise SystemExit(main())
