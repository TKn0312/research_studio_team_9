# Integration and Approval Guide

## Non-disruptive integration policy

This research package is isolated under `04_Product_Dataset/11_Insulation_Research_Expansion/`.
It must not modify:
- `10_Master_Database/.../v1.5.0/`
- existing Revit material mappings
- ThermalEngine code or outputs
- current ML training datasets and model packages
- synthetic or catalogue optimisation scripts/services

## Before ingestion

A release candidate must:
1. Use the existing product, variant and source schemas.
2. Have resolved product and variant identities.
3. Include traceable source references and property-level provenance.
4. Preserve nulls for unknown values.
5. Pass required-field, ID uniqueness and foreign-key checks.
6. Be reviewed and explicitly approved by the project owner.

## Ingestion

Use the project's existing `ingest_batch.py` only with a separately prepared batch
that matches its expected structure (`products[]`, `variants[]`, `sources[]`).
Follow the script's explicit approval requirement. Never pass the research
consolidated CSV or candidate registers directly to ingestion.

## Release

Do not call the research package v1.6.0 production data. A future v1.6.0 release
must be created through the project's normal versioning, validation, backup and
approval procedure.
