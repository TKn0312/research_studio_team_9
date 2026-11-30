# SpecSynth Master Database Integration Package v1.1

## Safety approach

This package is additive. It does not replace, rename, or edit any existing SpecSynth C# files.
It does not change the existing Revit commands, ProductCatalog, ProductLibraryService,
UnifiedProductDatasetLoader, ThermalEngine, NSGA-II, OptimisationExecutionService,
PythonEngineService, or OptimisationJsonService.

The SQLite database remains the consolidated research master. To avoid adding a new
SQLite provider dependency to the Revit add-in, this integration exports the verified
catalogue partition to the existing three-file JSON contract and then uses the existing
`ProductDatabaseReader.Load(products, variants, sources)` method.

## Package contents

- `SpecSynth_Master_Database_v1.0/`: the complete v1.0 SQLite master database package.
- `SpecSynth_Master_Database_v1.0/integration/python/export_master_to_revit_json.py`:
  exports products, variants and sources from SQLite.
- `SpecSynth_Master_Database_v1.0/integration/csharp/Services/Database/MasterDatabaseExportLoader.cs`:
  additive C# bridge that runs the exporter and calls the existing JSON reader.
- `SpecSynth_Master_Database_v1.0/integration/Run_Master_Database_Export.ps1`:
  Windows PowerShell helper.
- `SpecSynth_Master_Database_v1.0/integration/exports/revit_json/`:
  generated JSON files and export report.

## Exact installation paths

Project root:
`D:\02_LEARNING\02_Masters_IAAC_AI_Architecture\10-Term_01\03-Research Studio\SpecSynth_AI\`

Place/extract the package folder at:
`04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\`

Copy only this new C# file into the Revit project:
`integration\csharp\Services\Database\MasterDatabaseExportLoader.cs`
to:
`02_RevitPlugin\SpecSynthAI\SpecSynthAI\Services\Database\MasterDatabaseExportLoader.cs`

Create the `Services\Database` folder if it does not exist.

Do not overwrite any existing file. The new C# file is automatically included by the SDK-style project unless the csproj disables default compile items. No NuGet package or csproj change is required.

## Export test

The included JSON export has already been generated and checked from the packaged SQLite database.
Expected output:
- products.json: 182 products
- variants.json: 1,941 variants
- sources.json: 150 sources
- export_report.json

To regenerate on Windows, edit the PowerShell script's Python path if necessary, then run:
`integration\Run_Master_Database_Export.ps1`

Or run directly:
`python integration\python\export_master_to_revit_json.py --db database\SpecSynth_Master_v1.0.sqlite --out integration\exports\revit_json`

## C# bridge usage

The new class does not replace ProductDatabaseReader. It delegates JSON contract loading to it.

Example call from a future application service (do not wire into a live command until reviewed):
```csharp
var loader = new SpecSynthAI.Services.Database.MasterDatabaseExportLoader();

var database = await loader.LoadAsync(
    pythonExecutable: @"C:\Users\FawadSaleem\Anaconda3\envs\arch_ai\python.exe",
    exporterScriptPath: @"<project>\04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\integration\python\export_master_to_revit_json.py",
    sqliteDatabasePath: @"<project>\04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\database\SpecSynth_Master_v1.0.sqlite",
    exportDirectory: @"<project>\04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\integration\exports\revit_json");
```

The call is intentionally not inserted into an existing Revit command or UI yet. First compile the new class and run the export. Then we can select one existing entry point and integrate it with a controlled test.

## Existing code deliberately preserved

- `AssemblyOptimisation\Models\ProductDatabase.cs`
- `AssemblyOptimisation\Models\ProductDatabaseMetadata.cs`
- `AssemblyOptimisation\Models\ProductRecord.cs`
- `AssemblyOptimisation\Models\ProductVariant.cs`
- `AssemblyOptimisation\Services\ProductDatabaseReader.cs`
- `AssemblyOptimisation\Services\ProductPropertyReader.cs`
- `Models\Product.cs`
- `Models\ProductCatalog.cs`
- `UnifiedData\Models\UnifiedProductDataset.cs`
- `UnifiedData\Models\UnifiedProductRecord.cs`
- `UnifiedData\Services\UnifiedProductDatasetLoader.cs`
- `Services\ProductLibraryService.cs`
- `UnifiedData\Services\ProductVariantResolver.cs`
- `AssemblyOptimisation\Services\MultiObjective\UnifiedDatasetIntegrationService.cs`
- `AssemblyOptimisation\Services\MultiObjective\DatasetProvenanceGuard.cs`
- Existing ThermalEngine, Revit commands, dashboard and Stage 9.10 optimisation files.

## Data handling

- Main catalogue export includes the 182 main products, 1,941 variants and 150 sources.
- Synthetic records remain in their separate database tables and are not exported into the verified product JSON files.
- Preliminary EPD records remain in their separate partition and are not promoted into the product catalogue.
- Unknown values remain null.
- The exporter preserves original raw JSON and source IDs.
- Export does not change product verification status.

## Validation status

The packaged SQLite database structural validator completed 15/15 checks.
The Python export completed with exit code 0 and produced the expected counts.

Not yet verified:
- C# compilation in the user's Visual Studio/Revit environment.
- Revit runtime loading.
- UI integration.
- ThermalEngine recalculation of reference baselines.
- ML retraining or model performance.
- EPD PDF visual verification.

Do not treat package-level Python validation as proof of end-to-end Revit integration.
