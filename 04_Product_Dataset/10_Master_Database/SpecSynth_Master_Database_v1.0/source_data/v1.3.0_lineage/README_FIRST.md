# SpecSynth AI Expanded Research Dataset v1.3.0

## Release contents
- Preserved baseline: 19 products, 107 variants, 10 wall assemblies from source v1.2.0.
- EPD registry candidate register: 7 candidates. These are registry-verified candidate references, not yet fully extracted product impact records.
- Synthetic archetypes: 12 clearly marked archetypes.
- Synthetic thickness variants: 132.
- Synthetic multi-objective assembly scenarios: 720.

## Critical data governance
1. `SOURCE_CATALOGUE_V1.2.0` records are carried over from the user's source catalogue. Their property statuses and evidence IDs remain intact.
2. `EPD_REGISTRY_VERIFIED_CANDIDATE` means an EPD registry listing was found. It does NOT mean the PDF's GWP values, product identity match, or all technical properties have been extracted.
3. `SYNTHETIC_SCENARIO_ONLY` values are illustrative assumptions for code, pipeline, sensitivity and UI testing. They are NOT verified manufacturer data and must NOT be presented as specification-ready or used to claim model accuracy.
4. Do not merge synthetic values into the verified product database.
5. Do not use synthetic carbon/cost labels as real sustainability or cost evidence.
6. `thermal_surrogate_baseline_v2.csv` contains the existing 77 ThermalEngine-generated rows, with `TotalResistanceM2K_W` removed to avoid deterministic target leakage. It is not measured building data.
7. For real predictive validation, obtain independent simulation or measured outcomes and group splits by independent assembly family/project.

## Key files
- `02_Datasets/Products/product_master_verified_v1.2.0.csv`: flattened verified/source catalogue.
- `02_Datasets/Variants/product_variants_verified_v1.2.0.csv`: 107 original variants.
- `02_Datasets/Products/synthetic_product_archetypes_v1.0.csv`: 12 synthetic product archetypes.
- `02_Datasets/Variants/synthetic_product_variants_v1.0.csv`: 132 synthetic thickness variants.
- `02_Datasets/Environmental/epd_candidate_products.csv`: EPD candidates with impact fields intentionally blank.
- `06_ML/01_Datasets/thermal_surrogate_baseline_v2.csv`: existing 77-row baseline without leakage feature.
- `06_ML/01_Datasets/synthetic_multiobjective_assembly_scenarios_v1.0.csv`: 720 synthetic scenarios, 3 objectives/features.

## Recommended destination mapping
Copy the contents of `04_Product_Dataset/` into the existing project folder:
`SpecSynth_AI/04_Product_Dataset/`
The `02_RevitPlugin/` subtree is a separate code placement reference; copy its files into the existing solution at the matching paths, not into the product dataset folder.

## Next data acquisition work
For every EPD candidate, download and inspect the declaration PDF, then store:
- EPD registration and validity
- product/plant match
- declared unit and reference thickness/R-value
- GWP-total and GWP-fossil for A1-A3, A4, A5, C1-C4, D separately
- PCR and EN 15804 version
- geographic scope and validity date
Never compare EPD numbers until declared units, lifecycle modules, product thickness and scope are harmonised.

## Folder names
- `09_Source_Register`: EPD registry references and source evidence register.
- `03_Manufacturer_Documents/EPD_References`: place downloaded original EPD PDFs here.
- `06_ML/01_Datasets`: model-ready dataset versions, kept partitioned by provenance.
