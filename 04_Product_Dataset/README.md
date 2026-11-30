# SpecSynth Unified Product Database Architecture v1.1

## What is included

- `specsynth_product_schema_v1.1.0.json` — evolved JSON Schema. It retains the existing v1.0 property groups and adds explicit family/variant relationships and dataset lineage metadata.
- `specsynth_unified_product_database.json` — empty production database container. It intentionally contains zero product records; no manufacturer data has been invented or silently promoted.
- `specsynth_products_seed_v1.0.0.json` — unchanged seven-record development seed dataset.
- `specsynth_validation_cases.json` — empty container for controlled regression fixtures.
- `DATA_GOVERNANCE.md` — rules for data entry, verification and promotion.
- `MIGRATION_AND_IMPLEMENTATION_PLAN.md` — integration sequence for the Revit Material Library.

## Recommended project placement

Copy the files into:

```text
04_Product_Dataset/
├── 01_Schema/
│   └── specsynth_product_schema_v1.1.0.json
├── 02_Datasets/
│   ├── Development/
│   │   └── specsynth_products_seed_v1.0.0.json
│   ├── Production/
│   │   └── specsynth_unified_product_database.json
│   └── Validation/
│       └── specsynth_validation_cases.json
└── 04_Data_Documentation/
    ├── DATA_GOVERNANCE.md
    └── MIGRATION_AND_IMPLEMENTATION_PLAN.md
```

Keep the existing v1.0 schema and seed file as historical references. Do not overwrite the seven-record seed.

## Important

This package establishes the data architecture and containers. It does not claim that the production database is populated, nor that the current Revit UI already supports every v1.1 field. The next implementation task is to update the loader/model/validator/UI against v1.1 and regression-test the seven seed records before production promotion.
