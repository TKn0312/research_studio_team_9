# Dataset Usage Guide

## Recommended working sequence

1. Read `README_Insulation_Research.md`.
2. Review `SpecSynth_Insulation_Dataset_Review_and_Usage_Strategy_v1.0.docx`.
3. Review Phase 01 normalization and identity workbook.
4. Review Phase 02 verification workbooks for batches 01–03.
5. Treat batches 04–10 as research candidates requiring the same structured verification.
6. Do not begin batch 11–15 as if they already exist; collect and record them as new raw batches.
7. Rebuild staging only from reviewed evidence and resolved identities.
8. Run QA and inspect group-level split coverage before ML training.
9. Create a release candidate only after explicit approval.

## Status labels

- VERIFIED: evidence supports the specific property under the recorded conditions.
- PARTIALLY_VERIFIED: product identity or some properties are supported, but one or more required facts remain unverified.
- REVIEW_REQUIRED / UNRESOLVED: do not treat as approved.
- TRAINING_ELIGIBLE: task-specific flag; it is not universal approval for every ML task.
- CAND_* / VARCAND_*: temporary candidate keys, not production identifiers.

## ML cautions

Classification, clustering, anomaly detection and conductivity regression have different
eligibility requirements. Build separate exports and evaluation splits for each task.
Use product/split groups to prevent related variants crossing dataset partitions.
