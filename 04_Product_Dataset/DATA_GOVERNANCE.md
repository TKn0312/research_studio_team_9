# Data governance

## 1. Source of truth
The production JSON database is the canonical product catalogue. Development seed data and validation fixtures remain separate. Never merge them automatically.

## 2. Product-family and variant rules
- `product_family`: manufacturer range or family; may have no single selected thickness.
- `product_variant`: specific configuration/SKU; link to its family using `family_id`.
- `standalone_product`: record with no family/variant relationship.
- `available_variants` is a family-level convenience list. Use separate `product_variant` records when variant-specific properties, documents or BIM mappings need independent tracking.
- `variant_ids` on a family should reference existing variant `product_id` values.
- `parent_product_id` may be used on a variant as a reciprocal family reference; keep it consistent with `family_id`.

## 3. Property-level provenance
Each property value should preserve:
- value (null if unknown)
- unit
- status (manufacturer_declared, independently_verified, calculated, estimated, etc., using the schema's allowed vocabulary)
- evidence_ids
- method
- conditions

Never infer a missing property from a related product unless the inference is explicitly stored as calculated/estimated with method and evidence.

## 4. Evidence
Evidence records must identify source type, title, URL or local document reference, page where available, verification status, and the property paths they support. Keep evidence files in `03_Evidence` and use stable evidence IDs in product records.

## 5. Verification is not import approval
Preserve `verification.record_status` exactly as supplied. Product identity verification does not mean every technical property is verified. Revit import eligibility is a separate runtime decision requiring the specific fields and approval policy configured by the Revit importer.

## 6. Completeness is record-type aware
Do not require a single `thickness_mm` on a family record if it has a valid `available_variants` list. A specific variant intended for Revit material creation needs a positive thickness. Completeness, evidence coverage, verification and Revit import eligibility are separate outputs.

## 7. Data quality
- Null means unknown/not supplied, never zero.
- Store SI units consistently.
- Do not fabricate manufacturer values, variant dimensions, certifications, EPD metrics or prices.
- Keep source quotations and extracted values traceable to evidence.
- Record extraction date and review date.
- Retain incomplete records with explicit status and reasons.
- Do not use seed or test records as ML training data without separate approval and quality review.

## 8. Promotion to production
A record may be promoted only after identity review, source/evidence review, unit checks, duplicate checks and record-type assignment. Promotion must be logged in dataset metadata change_log and versioned.
