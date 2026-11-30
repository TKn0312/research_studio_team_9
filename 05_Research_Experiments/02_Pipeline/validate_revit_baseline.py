"""Validate a Revit wall baseline from a SpecSynth AI optimisation request.

This script does not run NSGA-II or modify the optimisation engine.
It independently calculates layer and assembly thermal resistance and
compares the result with baseline_assembly.u_value_w_m2k.
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path
from typing import Any

INTERNAL_SURFACE_RESISTANCE = 0.13  # m²·K/W; horizontal heat flow, external wall
EXTERNAL_SURFACE_RESISTANCE = 0.04  # m²·K/W
DEFAULT_ABSOLUTE_TOLERANCE = 0.0005  # W/(m²·K)


def finite_positive(value: Any, label: str) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise ValueError(f"{label} must be a numeric value.")
    number = float(value)
    if not math.isfinite(number) or number <= 0:
        raise ValueError(f"{label} must be positive and finite.")
    return number


def validate_and_calculate(request: dict[str, Any], tolerance: float) -> dict[str, Any]:
    baseline = request.get("baseline_assembly")
    if not isinstance(baseline, dict):
        raise ValueError("baseline_assembly is missing or is not an object.")

    layers = baseline.get("layers")
    if not isinstance(layers, list) or not layers:
        raise ValueError("baseline_assembly.layers must be a non-empty list.")

    calculated_layers = []
    seen_orders: set[int] = set()
    total_thickness_mm = 0.0
    layer_resistance = 0.0

    for index, layer in enumerate(layers, start=1):
        if not isinstance(layer, dict):
            raise ValueError(f"Layer {index} must be a JSON object.")

        order = layer.get("layer_order", index)
        if isinstance(order, bool) or not isinstance(order, int) or order < 1:
            raise ValueError(f"Layer {index}: layer_order must be a positive integer.")
        if order in seen_orders:
            raise ValueError(f"Duplicate layer_order: {order}.")
        seen_orders.add(order)

        name = str(layer.get("material_name") or "").strip()
        if not name:
            raise ValueError(f"Layer {order}: material_name is required.")

        thickness_mm = finite_positive(layer.get("thickness_mm"), f"Layer {order} thickness_mm")
        conductivity = finite_positive(
            layer.get("thermal_conductivity_w_mk"),
            f"Layer {order} thermal_conductivity_w_mk",
        )

        # Convert mm to m before applying R = thickness / conductivity.
        resistance = (thickness_mm / 1000.0) / conductivity
        total_thickness_mm += thickness_mm
        layer_resistance += resistance
        calculated_layers.append({
            "layer_order": order,
            "material_name": name,
            "thickness_mm": thickness_mm,
            "thermal_conductivity_w_mk": conductivity,
            "conductivity_source": layer.get("conductivity_source", ""),
            "thermal_resistance_m2k_w": resistance,
        })

    calculated_layers.sort(key=lambda item: item["layer_order"])
    expected_order = list(range(1, len(calculated_layers) + 1))
    actual_order = [item["layer_order"] for item in calculated_layers]
    if actual_order != expected_order:
        raise ValueError("layer_order values must be consecutive starting at 1.")

    total_resistance = (
        INTERNAL_SURFACE_RESISTANCE
        + layer_resistance
        + EXTERNAL_SURFACE_RESISTANCE
    )
    calculated_u_value = 1.0 / total_resistance

    declared_u_value = baseline.get("u_value_w_m2k")
    if declared_u_value is None:
        raise ValueError("baseline_assembly.u_value_w_m2k is required for comparison.")
    declared_u_value = finite_positive(declared_u_value, "baseline_assembly.u_value_w_m2k")

    declared_thickness = baseline.get("total_thickness_mm")
    thickness_matches = None
    if declared_thickness is not None:
        declared_thickness = finite_positive(declared_thickness, "baseline_assembly.total_thickness_mm")
        thickness_matches = math.isclose(total_thickness_mm, declared_thickness, rel_tol=0.0, abs_tol=0.01)

    absolute_difference = abs(calculated_u_value - declared_u_value)
    u_value_matches = absolute_difference <= tolerance

    return {
        "status": "PASS" if u_value_matches and thickness_matches is not False else "FAIL",
        "assembly_id": baseline.get("assembly_id"),
        "assembly_name": baseline.get("assembly_name"),
        "layer_count": len(calculated_layers),
        "layers": calculated_layers,
        "calculated_total_thickness_mm": total_thickness_mm,
        "declared_total_thickness_mm": declared_thickness,
        "thickness_matches_within_0_01_mm": thickness_matches,
        "layer_resistance_m2k_w": layer_resistance,
        "internal_surface_resistance_m2k_w": INTERNAL_SURFACE_RESISTANCE,
        "external_surface_resistance_m2k_w": EXTERNAL_SURFACE_RESISTANCE,
        "total_resistance_m2k_w": total_resistance,
        "calculated_u_value_w_m2k": calculated_u_value,
        "declared_u_value_w_m2k": declared_u_value,
        "absolute_u_value_difference_w_m2k": absolute_difference,
        "u_value_tolerance_w_m2k": tolerance,
        "u_value_matches": u_value_matches,
        "calculation_method": "steady_state_layer_resistance_with_horizontal_surface_resistances",
        "note": "This validates the baseline calculation only; it does not validate the XGBoost surrogate or run optimisation.",
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate a Revit assembly thermal baseline JSON request.")
    parser.add_argument("--request", required=True, type=Path, help="Path to the optimisation request JSON.")
    parser.add_argument("--tolerance", type=float, default=DEFAULT_ABSOLUTE_TOLERANCE,
                        help="Absolute U-value comparison tolerance in W/(m²·K).")
    parser.add_argument("--output", type=Path, default=None, help="Optional path for the validation report JSON.")
    args = parser.parse_args()

    try:
        if not args.request.is_file():
            raise FileNotFoundError(f"Request JSON not found: {args.request}")
        if not math.isfinite(args.tolerance) or args.tolerance < 0:
            raise ValueError("--tolerance must be finite and non-negative.")

        request = json.loads(args.request.read_text(encoding="utf-8"))
        if not isinstance(request, dict):
            raise ValueError("The request JSON root must be an object.")

        report = validate_and_calculate(request, args.tolerance)
        rendered = json.dumps(report, indent=2)
        print(rendered)
        if args.output:
            args.output.parent.mkdir(parents=True, exist_ok=True)
            args.output.write_text(rendered + "\n", encoding="utf-8")
        return 0 if report["status"] == "PASS" else 2

    except Exception as exc:
        error = {"status": "ERROR", "message": str(exc)}
        print(json.dumps(error, indent=2), file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
