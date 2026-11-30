# Stage 2 scope and decisions

1. Preserve every Stage 1 candidate row.
2. Audit missingness, constants, target range, duplicate IDs, group representation.
3. Compare target distributions by source dataset and data class.
4. Calculate descriptive numeric correlations.
5. Keep provenance columns intact.
6. Exclude total thermal resistance from model inputs to avoid mathematical target leakage.
7. Do not impute in this stage. Any imputation must be fitted inside cross-validation folds.
8. Synthetic and ThermalEngine records must be reported separately.
