# EPD environmental data — source-controlled workflow

This partition is reserved for Environmental Product Declaration (EPD) records. Keep it separate from:
- verified product/variant catalogue data;
- ThermalEngine surrogate outputs;
- synthetic product archetypes and synthetic assembly scenarios.

## Folder map
- `01_Registry_Candidates/` — candidate register copied from the current registry CSV.
- `02_EPD_PDFs/` — manually downloaded original EPD PDFs.
- `03_Raw_Text_Extraction/` — page-preserving text extraction output; never edit these files.
- `04_Reviewed_Environmental_Data/` — human-reviewed values and validation reports.

A registry candidate is not yet a usable environmental record. Numerical values remain blank until checked against the original PDF, including declared unit, product scope, lifecycle modules, indicator method, geography and validity.

## Important
Do not compare EPD values unless declared/functional units, PCR/version, system boundaries, impact method and product function are compatible. Do not silently convert units or infer missing module values.
