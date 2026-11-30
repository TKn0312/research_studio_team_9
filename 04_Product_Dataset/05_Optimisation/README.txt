SpecSynth AI — Verified Open Product Dataset v1.0.0

INSTALL
04_Product_Dataset/
  01_Schema/specsynth_verified_open_product_dataset_schema_v1.0.0.json
  02_Datasets/Development/specsynth_verified_open_products_v1.0.0.json
  05_Optimisation/
    candidate_ranker.py

WHAT IS INCLUDED
- UNILIN UTHERM Wall A with manufacturer-listed thickness variants and R-values.
- Baumit ProTherm EPS with manufacturer-listed thickness choices and declared approximate properties.
- ROCKWOOL Durock Energy SP with official manufacturer-declared properties; no variants added because variant thickness data was not captured.
- Placo BA 13 1200 for interior lining.
- Danosa DANOPOL 250 vapour barrier; wall-system use must be confirmed.

VERIFICATION
"Verified" here means the value was located in an official manufacturer source and linked to its source ID. It does not mean independently tested by SpecSynth. The dataset keeps manufacturer-declared, approximate, calculated, and missing values distinct.

USE THE MODEL
Run from the 05_Optimisation folder:
python candidate_ranker.py --max-thickness-mm 120 --top 10

The ranker selects insulation variants by highest R-value under a maximum thickness constraint. It is a deterministic optimisation baseline, not a trained ML model.

IMPORTANT ML DISTINCTION
A product catalogue is not enough to train a reliable supervised model. For ML training, SpecSynth needs a separate labelled dataset of assemblies with features (layer materials, thicknesses, lambda, climate, orientation, bridges, etc.) and targets (validated U-value, energy demand, embodied carbon, cost, or measured performance). The existing ThermalEngine can generate physics-based training examples after its calculations and assumptions are validated. Keep synthetic/simulated labels flagged as simulated; do not mix them with measured labels.

LIMITATIONS
- This first release is a verified starter catalogue, not a complete market survey.
- It does not yet contain verified structural masonry, concrete, steel stud, timber stud, render/adhesive, or sheathing product families.
- Do not infer fire resistance in minutes from reaction-to-fire Euroclass.
- Do not use a membrane or board outside its declared application without checking the complete system.
