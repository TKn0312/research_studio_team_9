// Runs the non-Revit core of each add-in feature and prints its results.
// Usage: Harness <products.json> <seed.json> <master export products.json> <catalogue v3 products.json> <pipeline export products.json>
using SpecSynthAI.Models;
using SpecSynthAI.Requirements;
using SpecSynthAI.Services;
using ThermalEngine.Models;
using ThermalEngine.Services;
using ThermalEngine.UI.Models;
using System.Globalization;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string F(double? v) => v.HasValue ? v.Value.ToString("0.####") : "null";

var catalog = ProductCatalog.Load(args[0]);

// ---------------------------------------------------------------- PROJECT REQUIREMENTS
Console.WriteLine("## PROJECT REQUIREMENTS (read from " + ProjectRequirementsStore.FilePath + ")");
var lambdaReq = ProjectRequirementsStore.LoadThermalConductivity();
Console.WriteLine($"lambda max  = {F(lambdaReq.MaximumAllowedValue)} {lambdaReq.Unit}");
Console.WriteLine($"ext U max   = {F(ProjectRequirementsStore.LoadExternalWallUValue().MaximumAllowedValue)}");
Console.WriteLine($"int U max   = {F(ProjectRequirementsStore.LoadInternalWallUValue().MaximumAllowedValue)}");
Console.WriteLine($"tolerance   = {F(ProjectRequirementsStore.LoadModerateTolerance().MaximumAllowedValue)}");
Console.WriteLine($"defaults    = lambda {F(RequirementDefaults.ThermalConductivity.MaximumAllowedValue)}");

// ---------------------------------------------------------------- COMPLIANCE CHECK / HEATMAP
Console.WriteLine("\n## COMPLIANCE CHECK + HEATMAP COLOUR (per product, at its thickness and at 100 mm)");
foreach (var p in catalog.Products)
{
    string thermal = ComplianceChecker.CheckThermalConductivity(p, lambdaReq);
    string t1 = ProductCatalog.CheckThicknessMatch(p, p.ThicknessMm);
    string t100 = ProductCatalog.CheckThicknessMatch(p, 100);
    var visual = ComplianceVisualStatusClassifier.Classify(p, t100, thermal);
    Console.WriteLine($"{p.ProductId,-34} thermal={thermal,-13} thk={t1,-14} thk100={t100,-14} heatmap={visual.Status}/{visual.Label}");
}
Console.WriteLine($"unmapped material -> {ComplianceChecker.CheckThermalConductivity(catalog.FindByRevitMaterialName("Rigid insulation"), lambdaReq)}");

// ---------------------------------------------------------------- PERFORMANCE DASHBOARD
Console.WriteLine("\n## PERFORMANCE DASHBOARD (plaster 15 + product + brick 115; U-value and classification)");
var calc = new ThermalCalculator();
var walls = new List<ProjectWallRecord>();
foreach (var p in catalog.Products.Where(p => p.ThermalConductivityWmK > 0))
{
    var thicknesses = p.AvailableThicknessesMm.Count > 0 ? p.AvailableThicknessesMm : new List<double> { p.ThicknessMm > 0 ? p.ThicknessMm : 100 };
    foreach (double t in thicknesses)
    {
        var layers = new List<ThermalLayer>
        {
            new() { LayerName = "Plaster", ThicknessMm = 15, ThermalConductivityWmK = 0.57 },
            new() { LayerName = p.ProductId, ThicknessMm = t, ThermalConductivityWmK = p.ThermalConductivityWmK },
            new() { LayerName = "Brick", ThicknessMm = 115, ThermalConductivityWmK = 0.77 },
        };
        var r = calc.CalculateAssembly(layers);
        walls.Add(new ProjectWallRecord
        {
            WallTypeName = $"{p.ProductId}_{t}mm",
            WallFunction = "Exterior",
            InstanceCount = 1,
            ThermalPerformance = new WallComparisonResult { AssemblyName = p.ProductId, IsValid = r.IsValid, UValue = r.UValue },
        });
    }
}
var classified = new ProjectThermalClassificationService().ClassifyProject(walls);
foreach (var w in classified.Walls)
    Console.WriteLine($"{w.WallTypeName,-40} U={F(w.UValue),-7} target={F(w.TargetUValue),-6} status={w.Status}");
Console.WriteLine($"good={classified.GoodCount} moderate={classified.ModerateCount} poor={classified.PoorCount}");

// ---------------------------------------------------------------- MATERIAL IMPORTER
Console.WriteLine("\n## MATERIAL IMPORTER (load each dataset, diagnostics + validation per record)");
var validator = new ProductValidationService();
foreach (string path in args.Skip(1))
{
    try
    {
        var lib = ProductLibraryService.Load(path);
        Console.WriteLine($"# {System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path))}/{System.IO.Path.GetFileName(path)}: {lib.DatasetName} {lib.DatasetVersion} total={lib.TotalProducts} ready={lib.ReadyForImport} incomplete={lib.Incomplete} blocked={lib.NotVerifiedOrBlocked}");
        foreach (var rec in lib.Records)
        {
            var diags = ProductLibraryService.EvaluateImportDiagnostics(rec);
            var v = validator.ValidateProduct(rec.ImportProduct);
            string diag = string.Join(";", diags.GroupBy(d => d.State).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"));
            Console.WriteLine($"  {rec.ProductId,-40} lambda={F(rec.ThermalConductivityWmK),-7} CS={F(rec.ImportProduct.CompressiveStrengthKPa),-6} diag[{diag}] validation={v.Status} errors={v.Errors.Count} warnings={v.Warnings.Count}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"# {path}: LOAD FAILED {ex.GetType().Name}: {ex.Message}");
    }
}

// ---------------------------------------------------------------- CATALOGUE VALIDATION (products.json)
Console.WriteLine("\n## PRODUCT VALIDATION of products.json");
var cv = validator.ValidateCatalog(catalog);
Console.WriteLine($"total={cv.TotalProducts} ready={cv.ReadyProducts} incomplete={cv.IncompleteProducts} invalid={cv.InvalidProducts}");
foreach (var p in catalog.Products)
{
    var v = validator.ValidateProduct(p);
    Console.WriteLine($"  {p.ProductId,-34} {v.Status,-12} errors=[{string.Join(" | ", v.Errors)}] warnings=[{string.Join(" | ", v.Warnings)}]");
}
