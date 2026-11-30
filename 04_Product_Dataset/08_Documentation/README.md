# SpecSynth AI — Product → Assembly → ThermalEngine → ML Pipeline v1.0.0

## What this package does
1. Extends the open manufacturer product starter dataset with additional source-backed products.
2. Generates conceptual external-wall layer-stack candidates.
3. Exports a queue for the **existing** SpecSynth ThermalEngine.
4. Imports ThermalEngine result JSON using a strict contract.
5. Builds labelled records only from completed engine/measured results.
6. Trains a baseline ML surrogate only when enough genuine labelled records exist.
7. Compares ML predictions with engine results and ranks evaluated assemblies.

## Important boundaries
- This package does not implement another thermal engine. The existing SpecSynth ThermalEngine remains the source of calculated U-values.
- The package cannot call your private C# ThermalEngine until its actual public API/DTO is connected. The queue and result contract provide that integration boundary.
- Candidate assemblies are conceptual combinations, not manufacturer-approved systems or construction-ready specifications. Check adhesive, render, fixings, fire barriers, moisture, condensation, thermal bridges, structural capacity and local code.
- The product facts are source-verified against official manufacturer pages, not independently lab-tested. Null means unknown.
- No ML model is trained from product variants alone. Do not treat thickness variants or calculated values as independent measured labels.

## Folder placement
Copy this folder into `04_Product_Dataset/` or keep it as a standalone workspace. The paths in the scripts are relative to this package root.

## Environment
Python 3.10+ recommended. For ML: `pip install pandas scikit-learn joblib`. Candidate generation and result import use Python standard library only.

## Run order
From this folder root:
```bash
python 04_Pipeline/generate_assembly_candidates.py --max-insulation-mm 160
```
Then connect `02_Datasets/Generated/thermal_engine_input_queue.json` to the existing C# ThermalEngine and export completed results in the format in `04_Pipeline/thermal_engine_result_contract.json`.

Import engine results:
```bash
python 04_Pipeline/import_thermal_engine_results.py --results path/to/thermal_engine_results.json
```

Train only when at least 30 eligible labels and multiple template groups exist:
```bash
pip install pandas scikit-learn joblib
python 06_ML/train_validate_model.py --min-records 30
```
Compare predictions to engine labels:
```bash
python 06_ML/compare_predictions_to_engine.py
```
Rank engine-evaluated assemblies:
```bash
python 05_Optimisation/rank_evaluated_assemblies.py --max-u-value 0.30 --top 20
```

## ThermalEngine adapter integration still required
The actual C# method and input/output DTO were not available in the project context used to build this package. Do not guess method names. To finish direct integration, map each queue record's ordered layers to the current ThermalEngine request model, call the existing engine, then export the result contract. No existing importer or ThermalEngine files are overwritten by this package.
