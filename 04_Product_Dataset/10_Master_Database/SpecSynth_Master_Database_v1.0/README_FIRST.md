# SpecSynth Master Database v1.0

## What this package is
A reproducible consolidation package built from the supplied:
- SpecSynth v1.5.0 dataset (canonical product/variant/source catalogue)
- SpecSynth Expanded Dataset v1.3.0 (lineage/manifest; its 19 product IDs and 107 variant IDs are already contained in v1.5.0 and are not appended again)
- EPD Preliminary Review Update v1.3 (7 EPD product records and 63 lifecycle-module records, retained in a separate preliminary partition)

## Included
- `database/SpecSynth_Master_v1.0.sqlite` — populated SQLite database
- `source_data/` — source JSON/CSV and ML export files used for the build
- `build_database.py` — reproducible database builder (Python standard library)
- `validate_database.py` — structural and referential integrity checks
- `ingest_batch.py` — controlled append pipeline for future reviewed product batches
- `templates/new_product_batch.template.json` — normalized ingestion template
- `reports/MASTER_DB_VALIDATION_v1.0.json` — validation report

## Initial record counts
- Products: 182
- Product variants: 1,941
- Sources: 150
- Actual manufacturer assemblies: 77
- Thermal reference baseline records: 4,753
- Synthetic archetypes: 18
- Synthetic variants: 216
- EPD preliminary products: 7
- EPD lifecycle module rows: 63
- ML variant export rows: 1,941

## Build / validate
Requires Python 3.10+; no third-party packages required.

```bash
python build_database.py
python validate_database.py
```

## Add future products
1. Prepare a normalized JSON batch using `templates/new_product_batch.template.json`.
2. Preserve source evidence and provenance. Use `null` for unknown values.
3. Keep product family and variant identity separate.
4. Run the import only after human review:
```bash
python ingest_batch.py path/to/reviewed_batch.json --approved
python validate_database.py
```
The importer rejects duplicate IDs, unknown product references and unknown source references. It uses a transaction and rolls back on failure.

## Data governance
- v1.5.0 is the canonical catalogue; v1.3.0 overlapping IDs are lineage, not extra records.
- EPD data is not auto-promoted to the main catalogue. No EPD-to-catalogue equivalence is assumed.
- Synthetic data remains separate from real products.
- Unknown values remain null; never substitute zero.
- Property-level evidence should be maintained. Product-level status must not imply all properties are verified.
- EPD Module D remains distinct from A-C.
- Do not treat reference baseline records as measured values or as proof that the current production ThermalEngine generated them.
- The supplied ML split/export is preserved, not retrained by this package.
- The database is a research master and is not a declaration that every source or value has been independently verified.

## Before production integration
1. Compile and test the C# loader against the actual Revit solution.
2. Recalculate thermal reference assemblies with the production ThermalEngine and store comparison results.
3. Complete EPD PDF visual review and resolve flagged conflicts.
4. Define property-level eligibility rules for thermal, GWP and cost objectives.
5. Rebuild ML splits after data changes; preserve group-wise split logic and keep synthetic data out of real-data evaluation.
6. Add schema migrations and release approval before production deployments.
