# Integrating SpecSynth v1.5.0 with Revit 2027 / .NET 10

1. **No breaking changes.** Field names, types and units of every v1.4.0 key are unchanged. The existing `ProductDatabaseReader.Load(products, variants, sources)` reads the three v1.5.0 core files as they are. Only the file names and the `dataset_version` change.
2. **New optional blocks.** Add `csharp/SpecSynthV15Models.cs`. `ProductVariantV15` is a superset of `ProductVariantV14`: `environmental`, `economic`, `property_provenance`, `extra_properties`, `mass_per_area_kg_m2` and `material_category_group`. Older records leave these null.
3. **Loader.** `SpecSynthV15Loader` enforces `dataset_version == "1.5.0"` and adds three things:
   * `WallLayerCandidates(verifiedOnly)` excludes glazing, per-m³ materials and attic-only loose fill automatically, because they have no layer R or carry the `attic_blowing_only_not_wall_layer` flag.
   * `WithGwpPerM2()` returns variants with GWP per m². Check `Environmental.PerM2Status`: values marked `EPD_DECLARED` or `MANUFACTURER_DECLARED` are declared; values marked `COMPUTED` were scaled from a per-m³ EPD.
   * `ReferenceU()` reproduces the reference baseline so you can diff it against ThermalEngine.
4. **ThermalEngine cross-check.** For each `CMP_V15_*` baseline record, compute U with ThermalEngine. Store `|ΔU|` alongside the record, and switch `calculation_engine` only after it matches within tolerance. Never relabel the reference records as ThermalEngine output.
5. **Glazing.** `G_glazing` variants hold the centre-of-glass `Ug_W_m2K` in `extra_properties`. Use them for window elements, not as opaque wall layers.
6. **Real vs hypothetical assemblies.** `Actual_Manufacturer_Assemblies_v1.5.0.json` holds manufacturer systems (Yoshino: MLIT 1-hour fire certificate and lab TLD). The baseline and scenario files hold `HYPOTHETICAL_GENERIC_COMBINATION` records only.
7. **ML.** Use `ml/SpecSynth_ML_variants_v1.5.0.parquet` with `recommended_split`. The split is grouped by certificate or product family, so no thickness variant leaks across splits. Train GWP models only on `target_gwp_a1_a3_kgco2e_m2`, which holds declared values only, and stratify by `gwp_declared_unit`.
8. **Tests.** Copy `csharp/SpecSynthV15Tests.cs` into your xUnit project and set `SPECSYNTH_DATA` to the `data/` folder.
