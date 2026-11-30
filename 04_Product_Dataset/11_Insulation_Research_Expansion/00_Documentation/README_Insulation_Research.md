# SpecSynth AI — Insulation Research Expansion Workspace

Package purpose
---------------
This package consolidates the insulation research and dataset-preparation artefacts currently available for SpecSynth AI into a safe, separate staging workspace.

IMPORTANT STATUS
----------------
This is a research/staging package, NOT a production database release.

At package assembly:
- Consolidated research batches 01–10 are available (60 research rows in the consolidated register).
- Detailed Phase 02 source/property verification deliverables are available for batches 01–04.
- Batch 04 now has a property-level desk verification workbook; it remains partially verified with unresolved conflicts. Batches 05–10 have research/staging artefacts and still require the same structured verification.
- Batches 11–15 have NOT been collected or verified in the available source material. Their folders are explicitly marked PENDING.
- No records are approved for master-database ingestion by this package.
- No production Product IDs or Variant IDs are assigned by this package.
- The existing Master Database v1.5.0, ML datasets, Revit workflows, ThermalEngine and optimisation workflows are not modified.

WHERE TO INSTALL
----------------
Copy the entire folder:
    SpecSynth_Insulation_Research_Expansion

into:
    <SpecSynth_AI project root>\04_Product_Dataset\

Expected destination:
    <SpecSynth_AI project root>\04_Product_Dataset\11_Insulation_Research_Expansion\

If you prefer to retain the package folder name as delivered, rename the outer folder to:
    11_Insulation_Research_Expansion

Do not copy individual staging CSVs into the existing v1.5.0 source_data folder.

FOLDER GUIDE
------------
00_Documentation/
    Methodology, usage strategy and operating instructions.

01_Raw_Research/
    Research batch source files and consolidated research register.
    Batch_11_PENDING through Batch_15_PENDING are placeholders, not completed research.

02_Verification/
    Phase 02 source/property verification outputs for batches 01–03,
    source registers and identity-resolution artefacts.

03_Normalized_Staging/
    Candidate product, candidate variant and normalized staging registers.
    CAND_* and VARCAND_* identifiers are temporary review keys only.

04_Quality_Assurance/
    Dataset audit and split-design notebooks, plus review/QA workbook.

05_Release_Candidates/
    Empty release-candidate area. Do not place files here until reviewed and approved.

HOW TO USE
----------
1. Keep the original batch files in 01_Raw_Research as immutable evidence snapshots.
2. Review property evidence in 02_Verification. A source URL alone does not prove every property.
3. Resolve product identity and variant/SKU relationships in the identity-resolution files.
4. Use the normalized staging registers as working data, not as production truth.
5. Run/review the QA notebooks and reports before preparing any release candidate.
6. Keep unknown or unsupported properties null. Do not convert unknown values to zero or infer values from unrelated products.
7. Preserve property context: declared/design/test conductivity, market, standard, thickness band, product form, installed density and source edition.
8. Only after explicit human approval should a separately prepared ingestion batch be passed to the existing ingestion pipeline.

DO NOT
------
- Do not overwrite Master Database v1.5.0.
- Do not overwrite the existing ML dataset or its split files.
- Do not assign production IDs to candidate records.
- Do not ingest the consolidated research CSV directly.
- Do not treat anomaly flags, similarity clusters or model predictions as verified product facts.
- Do not mix deterministic ISO 6946 assembly calculations with measured building-performance labels.
- Do not use candidate variants as confirmed manufacturer SKUs without evidence.

SAFE INTEGRATION PATH
---------------------
Raw evidence -> property verification -> identity resolution -> normalized staging
-> QA -> manual approval -> release-candidate JSON -> existing ingest_batch.py
(with its explicit approval mechanism) -> a future master database release.

The current project ingestion script and database builder should be used only after
the release candidate has been checked against the existing schemas and foreign keys.
The package does not include or replace those project scripts.

ML USAGE
--------
Do not train directly from raw research or staging files. Build a task-specific,
approved insulation ML export only after data approval and group-aware split design.
Keep product identity groups intact across train/validation/test. For conductivity
regression, exclude target-derived or algebraically linked inputs (including
thickness and thermal resistance) to prevent leakage.

VERSIONING
----------
The v1.0 labels in this package describe the research artefacts, not the production
master database. A future master release such as v1.6.0 is only a candidate until
the project's formal review and approval process is complete.
