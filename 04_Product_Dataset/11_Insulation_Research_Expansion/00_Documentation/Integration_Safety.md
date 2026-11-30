# Integration safety

This is a non-production research staging package.

Never replace the existing `10_Master_Database/.../v1.5.0/` data. Do not directly feed staging CSVs to `ingest_batch.py`. The existing ingestion pipeline expects a schema-compliant JSON batch with `products[]`, `variants[]`, and `sources[]`, and requires explicit approval. Only create that batch after identity resolution, property-level provenance review, QA and approval.

Existing Revit, ThermalEngine, compliance, ML and optimisation workflows remain untouched. A future master release must be separately versioned, backed up, validated and approved.
