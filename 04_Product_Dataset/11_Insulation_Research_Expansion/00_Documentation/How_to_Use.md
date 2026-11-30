# How to use this package

1. Extract the ZIP.
2. Copy `11_Insulation_Research_Expansion` into `SpecSynth_AI/04_Product_Dataset/`.
3. Open `04_Quality_Assurance/Consolidated_Reports/SpecSynth_Insulation_All_Batches_01-10_Consolidated_Verification_v1.0.xlsx`.
4. Start with `QA_Summary`, then `Batch_Status`, then `Consolidated_60_Records`.
5. Filter unresolved/conflict statuses and resolve them against the cited source and exact SKU/market/edition.
6. Keep unverified values null or flagged; do not silently overwrite.
7. Do not ingest until explicit approval and JSON/schema/foreign-key validation.

For ML: create a separate task-specific export only from approved records. Split by product identity group so related variants cannot cross train/validation/test. Exclude thickness and thermal resistance when predicting conductivity because they are mathematically linked to the target.


## Batches 11–15
Review `02_Verification/Batch_11_to_15/SpecSynth_Insulation_Batches11-15_Research_and_Verification_v1.1.xlsx`. It contains 15 candidates and source/caveat notes. Do not merge faced FOAMGLAS boards with unfaced slabs, do not collapse the face-specific fire classes of Kooltherm K21 FR, and do not infer conductivity or density for THERMO HANF Stuffing Wool.
