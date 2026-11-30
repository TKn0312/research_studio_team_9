# SpecSynth AI — Insulation Research Expansion
## Consolidated review package: Batches 01–10

### Installation location
Copy this entire folder into:

`<SpecSynth_AI project root>/04_Product_Dataset/`

The final folder name should be:

`11_Insulation_Research_Expansion`

Do not place any of these files inside or over the existing `10_Master_Database/.../v1.5.0/` folder.

### What this package contains
- Consolidated research register: 75 candidate records across batches 01–15 (60 in batches 01–10 plus 15 newly researched candidates in batches 11–15).
- Original raw batch files available for batches 02–10.
- Batch 01 records preserved in the consolidated register; a separate raw Batch 01 file was not available.
- Detailed Phase 02 verification workbooks for batches 01–04.
- Source-review register for all 8 Batch 04 records and 17 records across batches 05–10.
- Consolidated staging CSV and QA workbook.
- Existing candidate product/variant registers and identity review.
- Existing dataset audit, improvement and split-design notebooks.
- Batch 11–15 folders marked PENDING because those batches were not present in the available source files.

### Verification status — read carefully
This is the consolidated **research and desk-verification package**, not a fully approved production catalogue.

- 75 candidate records are consolidated from batches 01–15.
- Detailed prior property verification exists for selected records in batches 01–03; Batch 04 has an 8-candidate review.
- Batches 05–10 have source-level desk checks captured in the consolidated verification register. Batches 11–15 add 15 manufacturer/technical-assessment-based candidates; some properties remain unverified or edition-dependent.
- The workbook deliberately preserves unresolved conflicts and evidence gaps.
- Batch 11–15 are not included as completed research.
- Zero records are approved for production ingestion.
- Zero production Product IDs or Variant IDs are assigned.
- Existing master v1.5.0, ML datasets, Revit code, ThermalEngine and optimisation workflows have not been changed.

### Important findings and caveats
- DANOPREN TR values vary by selected thickness/market/source edition. Keep variant-specific λ and R values; do not store a single global value.
- Recticel Eurothane GP has a compressive-strength discrepancy between staging and current manufacturer page.
- IndiTherm source documents report differing λ values (0.040 in LCA technical table and 0.039 on current product page); preserve source edition/market until reconciled.
- Hunton Nativo certificate 3397 text shows validity until 2024-10-01; obtain current renewal before production approval.
- Supafil installed density must not be confused with bulk density.
- Cellulose and blown-in wood fibre densities are application/installation dependent.
- Aerogel current Thermablok 2026 TDS differs from the older staging source; preserve document edition and thickness-specific properties.
- For every property, distinguish λD from λB/λdesign/λtr and preserve the test/standard and conditions.
- A product page or source URL does not automatically verify every property in the staging row.

### Folder guide
- `00_Documentation/` — installation, use and integration instructions.
- `01_Raw_Research/` — original research inputs and pending batch placeholders.
- `02_Verification/` — Phase 02 reviews, source registers and identity resolution.
- `03_Normalized_Staging/` — normalized candidate products, variants and sources.
- `04_Quality_Assurance/` — consolidated workbook, QA and audit notebooks.
- `05_Release_Candidates/` — intentionally empty until records are approved.

### Safe workflow
1. Keep the raw research files immutable.
2. Review `04_Quality_Assurance/Consolidated_Reports/SpecSynth_Insulation_All_Batches_01-10_Consolidated_Verification_v1.0.xlsx`.
3. Filter `Consolidated_60_Records` by `consolidated_verification_status`.
4. Resolve identity, market, SKU, thickness and document-edition conflicts.
5. Update property-level evidence with exact sources and conditions.
6. Run QA and split-group checks.
7. Obtain explicit human approval.
8. Only then create a schema-compliant JSON batch for the existing `ingest_batch.py`.

### Never do this
- Do not ingest the consolidated research CSV directly.
- Do not overwrite master v1.5.0.
- Do not assign production IDs to candidate records.
- Do not train ML models directly from raw or unapproved staging.
- Do not convert missing properties to zero or infer values from a different product.
- Do not combine λD, λB, λtr or thickness-dependent values into one generic conductivity.
- Do not treat ML predictions, clusters or anomaly flags as manufacturer facts.

### Relationship to the existing SpecSynth workflow
This folder is isolated staging. It does not alter:
- the current master database;
- Revit material import or Unified Material Library;
- ThermalEngine or compliance calculations;
- the existing insulation ML source dataset;
- synthetic NSGA-II or catalogue discrete-variant optimisation;
- PythonEngineService or existing Revit integration.

A future v1.6.0 is only a release candidate until it passes schema validation, QA, backup and explicit approval.
