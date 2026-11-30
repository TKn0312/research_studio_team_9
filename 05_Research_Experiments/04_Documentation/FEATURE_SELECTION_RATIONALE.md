# Feature selection rationale

## Experiment A — synthetic-only
Full set:
- substrate_resistance_m2k_w
- substrate_thickness_mm
- insulation_thickness_mm
- insulation_lambda_w_mk
- lining_thickness_mm
- lining_lambda_w_mk
- total_thickness_mm

Compact set omits substrate thickness and total thickness. Substrate resistance represents substrate thermal contribution; total thickness overlaps with layer thicknesses. The comparison is an empirical ablation, not a claim that either representation is universally superior.

## Experiment B — cross-source
Shared features:
- insulation_thickness_mm
- total_thickness_mm

Both are populated for all 720 synthetic and 77 ThermalEngine records. A second insulation-only ablation tests whether total thickness adds value. These two features are correlated, so compare both configurations.

## Exclusions
- number_of_layers: constant across all candidates.
- total resistance: mathematically linked to U-value and therefore target leakage.

## Interpretation
The ThermalEngine evaluation set has 77 records across seven groups. Report its limited group coverage. The exercise tests transfer from synthetic scenarios to a deterministic calculation baseline, not measured building performance.
