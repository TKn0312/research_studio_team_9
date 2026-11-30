# SpecSynth Global Product Database — v1.5.0

v1.5.0 adds new records on top of v1.4.0. All 60 products, 1,424 variants, 66 sources, 2,724 baseline records and 960 scenario rows from v1.4.0 are copied with every key and value unchanged. The validator checks this. New records use the same field names and add only **optional** blocks: `environmental`, `economic`, `property_provenance`, `extra_properties` and `material_category_group`.

## Final report (brief §14)

| Item | Value |
|---|---|
| Web searches run | 19 |
| Pages/documents fetched (attempts / with usable data) | 49 / 39 |
| Evidence sources added | 81 (34 read directly in this session + 47 manufacturer URLs from your three datasets) |
| New product records | 122 (118 new families + 4 Celcon grade records that refine the existing v1.2.0 family) |
| New product variants | **517** |
| New variants with a manufacturer-defined thickness | 506 (66 of these are glazing-unit configurations; 11 concrete mixes are declared per m³ and have no thickness) |
| VERIFIED / PARTIALLY_VERIFIED / PRELIMINARY variants | 299 / 211 / 7 |
| ESTIMATED records | 0 in the real files. The λ values that the Yoshino dataset author assumed are kept only as clearly labelled extra fields |
| SYNTHETIC records | 234 (carried forward unchanged, in the separate Synthetic_* files) |
| COMPUTED records | 4,753 reference-baseline records (2,029 new) + 600 new NSGA-II rows |
| Rejected records | 10 (Saint-Gobain UK rows with no source URL or no datasheet) |
| Duplicate records | 0 duplicate IDs. Celcon is linked to its legacy family, and two ACERMI certificates with identical values are flagged |
| Categories with new products | 7 of 8 (no metals; category H is missing): insulation 23, masonry 8, concrete 11, timber/bio-based 2 (Stora Enso CLT, IsoHemp hemp-lime blocks), boards 29, envelope 7, glazing 42 |
| New products with complete thermal properties (λ + ρ + c) | 3 |
| New products with GWP | 57 (164 variants) |
| New products with cost | 6 (10 variants, UK merchant prices) |
| **1,000 additional real variants target achieved?** | **No: 517 were achieved.** No rows were padded or invented to reach the target |

Coverage for every property is in `data/DATA_QUALITY_REPORT_v1.5.0.json` (`coverage_percent`). For new variants: thickness 97.9%, R 80.3%, λ 78.5%, density 50.9%, mass/m² 54.2%, fire 66.2%, GWP A1–A3 31.7%, price 1.9%.

## Files

| File | Content |
|---|---|
| `data/Global_Products_v1.5.0.json` | 182 products (60 from v1.4.0 + 122 new) |
| `data/Global_Product_Variants_v1.5.0.json` | 1,941 variants (1,424 + 517) |
| `data/Global_Sources_v1.5.0.json` | 150 sources (66 + 84, of which 3 are discovery-only) |
| `data/Synthetic_Product_*_v1.5.0.json` | Synthetic archetypes and variants, carried forward unchanged and kept separate |
| `data/ThermalEngine_Baseline_v1.5.0.json` | 4,753 reference ISO 6946 calculations. **Not ThermalEngine output** |
| `data/MultiObjective_Scenarios_v1.5.0.json` | 960 v1.4.0 rows (synthetic carbon/cost) + 600 v1.5.0 rows (all inputs real) |
| `data/Actual_Manufacturer_Assemblies_v1.5.0.json` | 46 Yoshino certified partition systems + 31 Magon panels, kept separate from hypothetical combinations |
| `data/DATA_QUALITY_REPORT_v1.5.0.json` | 53 checks, coverage, audit, rejections, search log, limitations |
| `data/DATASET_MANIFEST_v1.5.0.json` | Counts and SHA-256 checksums |
| `schemas/` | JSON Schema 2020-12 for every data file |
| `csv/` | Product summary, variant summary, source register |
| `ml/` | ML-ready variant table (CSV and Parquet), assembly U table, split and target notes |
| `csharp/` | V15 models, loader and xUnit tests (not compiled here) |
| `scripts/`, `extract/` | Full build pipeline, raw extraction tables and the validator |

## Where the new data comes from

* **EPDs read in this session:** URSA glass wool and XPS (9 EPDs with GWP per thickness), Stora Enso CLT, Xella Ytong, Knauf AQUAPANEL, STRABAG and Acheron ready-mix concrete, Knauf Danogips plasterboards.
* **Manufacturer datasheets:** Amorim expanded cork, IsoHemp, H+H Celcon, Wienerberger Porotherm, STEICO, Promat, A. Proctor Spacetherm aerogel, AGC and Guardian glazing (Ug, light transmittance, solar factor, GWP per m²), and the Stora Enso CLT panel range.
* **ACERMI certificates:** cellulose (CAVAC, IGLOO), recycled cotton, and wood-wool boards (Celenit, Teknofibre, Polyfibre, Stisolith).
* **Your datasets:** Saint-Gobain UK, Magon Master Panel and Yoshino Gypsum. Their properties keep the original source URL. The `provenance_channel` field marks them as `user_supplied_dataset`, and their status is PARTIALLY_VERIFIED unless the audit confirmed them. Magon Master-F was checked against the catalogue PDF and matched. The british-gypsum.com pages could not be reached.

## Rules applied

* Every property has its own status and evidence ID. Unknown values are null, never zero.
* GWP keeps its original declared unit. Per-m² values scaled from per-m³ EPDs are labelled `COMPUTED`. GWP-total and GWP-fossil are stored separately and never mixed silently.
* Prices are UK merchant list prices only, labelled `market_merchant_list_price`. No manufacturer prices were found, and none were invented.
* The NSGA-II cost objective is inactive (`min_cost: null`) because only 1 of the 4 layers has a real price.

## Run the validator
```
pip install jsonschema pandas pyarrow
V14_DIR=<path to v1.4.0 data> python scripts/validate_v15.py .
```
