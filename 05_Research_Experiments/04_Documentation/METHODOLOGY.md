# Stage 4 methodology

## Why GroupKFold?
The synthetic dataset contains repeated thickness variants within each assembly
family. Random row splitting can put variants from the same family in both train
and test. GroupKFold keeps complete assembly groups together.

## Why preprocessing pipelines?
Median imputation and scaling are fitted separately inside each training fold.
This prevents information from the held-out fold influencing preprocessing.

## Metrics
- MAE: average absolute prediction error in W/m²K.
- RMSE: penalises larger errors more strongly.
- R²: variance explained relative to predicting the mean.
- Fit/predict seconds: computational cost.

## Models
- Random Forest: tree ensemble baseline.
- XGBoost: gradient-boosted trees.
- CatBoost: gradient boosting implementation.
- MLP: feed-forward neural network.

## Limits
The labels are synthetic or deterministic simulation outputs. Do not call them
measured performance. Experiment B's seven evaluation groups are a small basis
for transfer conclusions.
