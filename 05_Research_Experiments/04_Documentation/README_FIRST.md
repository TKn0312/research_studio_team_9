# Stage 7.5 — Pareto Solution Reliability / Surrogate Sensitivity

This stage evaluates all 40 feasible material/thickness candidates using both exported surrogates:
- XGBoost A Compact (5 inputs, includes conductivity)
- Random Forest B Shared (2 inputs, excludes conductivity)

It compares predictions and independently derives Pareto fronts under the same illustrative carbon/cost objectives.

Run:
`python 02_Pipeline/run_stage7_5_reliability.py`

Important interpretation:
- This is a model-sensitivity comparison, not an independent accuracy test.
- RF cannot distinguish different materials when thickness and total thickness are identical because it does not receive conductivity.
- XGBoost phenolic candidates use lambda=0.020 W/mK, below the training minimum. Treat those predictions as extrapolations.
- No direct ThermalEngine candidate-by-candidate validation is claimed.
- Carbon and cost are illustrative.
