# Migration and implementation plan

## Phase A — Preserve current baseline
1. Keep the current working Material Library build and the seven-record seed unchanged.
2. Keep the v1.0 schema as a historical reference.
3. Add v1.1 schema and the empty production/validation containers alongside them.

## Phase B — Update application data layer
Implement the following concepts in the Revit plugin (names are proposed):
- `UnifiedProductRecord`: preserves the complete JSON record.
- `ProductFamily` / `ProductVariant` semantics through `record_type`, `family_id`, `parent_product_id`, `variant_ids`.
- `ProductCompletenessResult`: record-type-aware completeness and detailed reasons.
- `ProductVerificationResult`: preserves and evaluates verification independently.
- `RevitImportEligibilityResult`: strict import-specific checks, separate from completeness.

Do not flatten the canonical record into the legacy `Product` model as the primary storage representation. If the existing importer still requires `Product`, create a deliberate adapter at the import boundary only.

## Phase C — Record-type-aware completeness
- Family: may pass family-level core completeness with no single thickness when available variants are declared.
- Variant: requires its own valid thickness when thickness is needed for the selected Revit material configuration.
- Standalone product: apply its declared record requirements.
- Missing technical values remain missing and are reported; family completeness must not imply technical-property completeness.

## Phase D — Material Library UI
Show separate dimensions:
- Record completeness
- Verification status
- Evidence coverage
- Revit import eligibility

Provide sections for identification, classification, each property group, variants, documentation, verification/evidence, BIM mapping and raw JSON.

## Phase E — Regression tests
Use the seven-record development seed and controlled validation fixtures. Check:
- MAGON: family/standalone classification and identity verification remain distinct from import approval.
- Utherm: family/variant thickness handling does not falsely fail a family record.
- Knauf and ROCKWOOL: available thickness arrays are recognised at family level.
- Isover and SOPRAPIR: genuine missing data remains visible.
- URSA: EPD/family-reference data is not mistaken for a purchasable verified SKU.
- No record is silently dropped or rewritten.

## Phase F — Production promotion
Populate `specsynth_unified_product_database.json` only with reviewed manufacturer records. Promote records explicitly; never copy the seed wholesale. Record provenance and version changes.
