# Data policy and canonical schema

The builder accepts the existing ThermalEngine baseline, synthetic assembly scenarios,
and the existing assembly feature/label pair. It retains provenance fields and adds
canonical feature names.

Canonical inputs:
- substrate_resistance_m2k_w
- substrate_thickness_mm
- insulation_thickness_mm
- insulation_lambda_w_mk
- lining_thickness_mm
- lining_lambda_w_mk
- total_thickness_mm
- number_of_layers

Target:
- target_u_value_w_m2k

Excluded leakage fields:
- total resistance (`r_total_m2k_w`, `R_total_m2K_W`, `TotalResistanceM2K_W`)

A row is a candidate only if it has a finite target and at least one input feature.
This is a permissive candidate flag, not a guarantee that the row is ready for a
specific model. Model-specific completeness and imputation are handled downstream.
