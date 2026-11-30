"""
SpecSynth AI dataset governance validator.

Run from this folder or any working directory:
    python validate_dataset_governance.py --dataset-root "PATH_TO_04_Product_Dataset"

Policy:
- Verified/source, EPD candidate, deterministic surrogate, and synthetic scenario
  datasets are checked separately.
- Synthetic rows are never accepted as verified or empirical training records.
- Missing values are not imputed.
- U = 1/R leakage feature is forbidden in the baseline ML feature table.
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path
from typing import Any

import pandas as pd


def read_csv(path: Path) -> pd.DataFrame:
    if not path.exists():
        raise FileNotFoundError(f"Required dataset not found: {path}")
    return pd.read_csv(path)


def check_unique(df: pd.DataFrame, column: str, label: str, errors: list[str]) -> None:
    if column not in df.columns:
        errors.append(f"{label}: missing required ID column '{column}'.")
        return
    duplicates = int(df[column].duplicated().sum())
    if duplicates:
        errors.append(f"{label}: {duplicates} duplicate values in '{column}'.")


def check_boolean_partition(
    df: pd.DataFrame, expected_synthetic: bool, label: str, errors: list[str]
) -> None:
    if "synthetic_record" not in df.columns:
        errors.append(f"{label}: missing synthetic_record provenance flag.")
        return
    values = df["synthetic_record"].fillna(False).astype(str).str.lower()
    actual_synthetic = values.isin(["true", "1", "yes"])
    if expected_synthetic and not actual_synthetic.all():
        errors.append(f"{label}: synthetic partition contains rows not marked synthetic.")
    if not expected_synthetic and actual_synthetic.any():
        errors.append(f"{label}: synthetic rows found in a non-synthetic partition.")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--dataset-root",
        required=True,
        help="Path to SpecSynth_AI/04_Product_Dataset",
    )
    args = parser.parse_args()
    root = Path(args.dataset_root).expanduser().resolve()

    errors: list[str] = []
    warnings: list[str] = []
    results: dict[str, Any] = {}

    # 1. Source catalogue: preserve source records and provenance.
    source_products_path = root / "02_Datasets" / "Products" / "product_master_verified_v1.2.0.csv"
    source_variants_path = root / "02_Datasets" / "Variants" / "product_variants_verified_v1.2.0.csv"
    source_products = read_csv(source_products_path)
    source_variants = read_csv(source_variants_path)

    check_unique(source_products, "product_id", "Verified products", errors)
    check_unique(source_variants, "variant_id", "Verified variants", errors)
    check_boolean_partition(source_products, False, "Verified products", errors)
    check_boolean_partition(source_variants, False, "Verified variants", errors)

    if "data_class" in source_products:
        bad = ~source_products["data_class"].eq("SOURCE_CATALOGUE_V1.2.0")
        if bad.any():
            errors.append("Verified products: unexpected data_class values detected.")
    if "data_class" in source_variants:
        bad = ~source_variants["data_class"].eq("SOURCE_CATALOGUE_V1.2.0")
        if bad.any():
            errors.append("Verified variants: unexpected data_class values detected.")

    # 2. EPD candidates: registry references only until PDF extraction is completed.
    epd_path = root / "02_Datasets" / "Environmental" / "epd_candidate_products.csv"
    epd = read_csv(epd_path)
    check_unique(epd, "product_id", "EPD candidates", errors)
    if "data_class" in epd and not epd["data_class"].eq("EPD_REGISTRY_VERIFIED_CANDIDATE").all():
        errors.append("EPD candidate table contains an unexpected data_class.")
    for col in ["gwp_total_kgco2e", "gwp_a1_a3_kgco2e"]:
        if col in epd.columns and epd[col].notna().any():
            warnings.append(
                f"EPD candidate table has populated {col}; verify PDF extraction, "
                "declared unit, lifecycle module, geography and validity before use."
            )

    # 3. Synthetic archetypes must be explicitly labelled synthetic.
    synthetic_products_path = root / "02_Datasets" / "Products" / "synthetic_product_archetypes_v1.0.csv"
    synthetic_variants_path = root / "02_Datasets" / "Variants" / "synthetic_product_variants_v1.0.csv"
    synthetic_products = read_csv(synthetic_products_path)
    synthetic_variants = read_csv(synthetic_variants_path)

    check_unique(synthetic_products, "product_id", "Synthetic products", errors)
    check_unique(synthetic_variants, "variant_id", "Synthetic variants", errors)
    check_boolean_partition(synthetic_products, True, "Synthetic products", errors)
    check_boolean_partition(synthetic_variants, True, "Synthetic variants", errors)

    # 4. Existing ThermalEngine baseline is a deterministic surrogate dataset.
    baseline_path = root / "06_ML" / "01_Datasets" / "thermal_surrogate_baseline_v2.csv"
    baseline = read_csv(baseline_path)
    check_unique(baseline, "RecordId", "Thermal surrogate baseline", errors)
    if "TotalResistanceM2K_W" in baseline.columns:
        errors.append(
            "Thermal surrogate baseline contains TotalResistanceM2K_W, "
            "which leaks UValue_Wm2K through U = 1/R."
        )
    if "UValue_Wm2K" not in baseline.columns:
        errors.append("Thermal surrogate baseline is missing UValue_Wm2K target.")
    if "TargetProvenance" in baseline:
        if not baseline["TargetProvenance"].eq("THERMALENGINE_DETERMINISTIC_SURROGATE").all():
            errors.append("Thermal surrogate baseline has unexpected target provenance.")
    else:
        warnings.append("Baseline lacks TargetProvenance column.")

    # 5. Synthetic multi-objective scenarios stay in a separate table.
    scenarios_path = root / "06_ML" / "01_Datasets" / "synthetic_multiobjective_assembly_scenarios_v1.0.csv"
    scenarios = read_csv(scenarios_path)
    check_unique(scenarios, "simulation_id", "Synthetic assembly scenarios", errors)
    check_boolean_partition(scenarios, True, "Synthetic assembly scenarios", errors)
    for provenance_col in ["target_provenance", "carbon_provenance", "cost_provenance"]:
        if provenance_col not in scenarios.columns:
            errors.append(f"Synthetic scenarios: missing {provenance_col}.")
    if "data_class" in scenarios and not scenarios["data_class"].eq("SYNTHETIC_SCENARIO_SIMULATION").all():
        errors.append("Synthetic scenarios: unexpected data_class values.")

    # 6. Ensure no synthetic product IDs accidentally appear in verified product table.
    synthetic_ids = set(synthetic_products["product_id"].astype(str))
    verified_ids = set(source_products["product_id"].astype(str))
    overlap = synthetic_ids.intersection(verified_ids)
    if overlap:
        errors.append(f"Synthetic product IDs found in verified catalogue: {sorted(overlap)}")

    results = {
        "verified_products": len(source_products),
        "verified_variants": len(source_variants),
        "epd_registry_candidates": len(epd),
        "synthetic_products": len(synthetic_products),
        "synthetic_variants": len(synthetic_variants),
        "thermal_surrogate_records": len(baseline),
        "synthetic_assembly_scenarios": len(scenarios),
        "verified_and_synthetic_product_id_overlap": len(overlap),
        "errors": errors,
        "warnings": warnings,
        "status": "PASS" if not errors else "FAIL",
    }

    report_path = root / "06_ML" / "03_Validation" / "dataset_governance_validation_report.json"
    report_path.parent.mkdir(parents=True, exist_ok=True)
    report_path.write_text(json.dumps(results, indent=2), encoding="utf-8")

    print(json.dumps(results, indent=2))
    print(f"\nReport saved to: {report_path}")
    return 0 if not errors else 1


if __name__ == "__main__":
    raise SystemExit(main())
