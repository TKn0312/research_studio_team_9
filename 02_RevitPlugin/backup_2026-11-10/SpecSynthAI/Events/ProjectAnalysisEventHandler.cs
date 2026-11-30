using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Models;
using SpecSynthAI.Services;

using ThermalEngine.Models;
using ThermalEngine.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SpecSynthAI.Events
{
    public class ProjectAnalysisEventHandler : IExternalEventHandler
    {
        private readonly RevitWallExtractionService _extractionService;
        private readonly ThermalCalculator _thermalCalculator;

        private Action<ProjectAnalysisResult>? _completed;

        public ProjectAnalysisEventHandler()
        {
            _extractionService = new RevitWallExtractionService();
            _thermalCalculator = new ThermalCalculator();
        }

        public void RequestAnalysis(
            Action<ProjectAnalysisResult> completed)
        {
            _completed = completed ??
                throw new ArgumentNullException(nameof(completed));
        }

        public void Execute(UIApplication application)
        {
            ProjectAnalysisResult result;

            try
            {
                UIDocument? uiDocument = application.ActiveUIDocument;

                if (uiDocument == null)
                {
                    result = ProjectAnalysisResult.Failed(
                        "No active Revit document is available.");

                    Complete(result);
                    return;
                }

                Document document = uiDocument.Document;

                // 1. Load product catalogue
                string assemblyDirectory =
                    Path.GetDirectoryName(
                        typeof(ProjectAnalysisEventHandler)
                            .Assembly.Location) ?? "";

                string catalogPath = Path.Combine(
                    assemblyDirectory,
                    "products.json");

                if (!File.Exists(catalogPath))
                {
                    result = ProjectAnalysisResult.Failed(
                        "Product catalogue not found:\n" + catalogPath);

                    Complete(result);
                    return;
                }

                ProductCatalog catalog =
                    ProductCatalog.Load(catalogPath);

                // 2. Collect placed walls
                List<Wall> walls =
                    new FilteredElementCollector(document)
                        .OfClass(typeof(Wall))
                        .WhereElementIsNotElementType()
                        .Cast<Wall>()
                        .Where(wall => wall.WallType != null)
                        .ToList();

                if (walls.Count == 0)
                {
                    result = ProjectAnalysisResult.Failed(
                        "No placed walls were found in this project.");

                    Complete(result);
                    return;
                }

                // 3. Group walls by wall type
                var wallGroups = walls.GroupBy(
                    wall => wall.WallType.Id.Value);

                var wallRecords = new List<ProjectWallExportRecord>();

                foreach (var group in wallGroups)
                {
                    Wall representativeWall = group.First();

                    WallType wallType = representativeWall.WallType;

                    var record = new ProjectWallExportRecord
                    {
                        WallTypeName = wallType.Name,

                        // Extract Revit's built-in wall function.
                        // Examples: Interior, Exterior, Foundation.
                        WallFunction = wallType.Function.ToString(),

                        WallTypeId = wallType.Id.Value,

                        InstanceCount = group.Count(),

                        RepresentativeWallId = representativeWall.Id.Value,

                        InstanceIds = group
                            .Select(wall => wall.Id.Value)
                            .ToList()
                    };

                    try
                    {
                        // 4. Extract assembly
                        WallAssembly assembly =
                            _extractionService.ExtractAssembly(
                                document,
                                representativeWall,
                                catalog);

                        record.Assembly = new ProjectWallExportAssembly
                        {
                            AssemblyName = assembly.AssemblyName,

                            Layers = assembly.Layers.Select(layer =>
                                new ProjectWallExportLayer
                                {
                                    LayerName = layer.LayerName,
                                    ThicknessMm = layer.ThicknessMm,
                                    ThermalConductivityWmK =
                                        layer.ThermalConductivityWmK,
                                    ConductivitySource =
                                        (int)layer.ConductivitySource
                                }).ToList()
                        };

                        // 5. Calculate thermal performance
                        ThermalCalculationResult calculation =
                            _thermalCalculator.CalculateAssembly(
                                assembly.Layers);

                        record.ThermalPerformance =
                            new WallComparisonResult
                            {
                                AssemblyName = assembly.AssemblyName,
                                IsValid = calculation.IsValid,
                                LayerResistance = calculation.LayerResistance,
                                InternalSurfaceResistance =
                                    calculation.InternalSurfaceResistance,
                                ExternalSurfaceResistance =
                                    calculation.ExternalSurfaceResistance,
                                TotalResistance = calculation.TotalResistance,
                                UValue = calculation.UValue,
                                LayerResults = calculation.LayerResults.ToList(),
                                Errors = calculation.Errors.ToList()
                            };
                    }
                    catch (Exception ex)
                    {
                        record.ExtractionError = ex.Message;
                    }

                    wallRecords.Add(record);
                }

                // 6. Rank valid assemblies
                var validResults = wallRecords
                    .Where(record =>
                        record.ThermalPerformance?.IsValid == true &&
                        record.ThermalPerformance.UValue.HasValue)
                    .OrderBy(record =>
                        record.ThermalPerformance!.UValue)
                    .ToList();

                foreach (var record in validResults)
                {
                    record.ThermalPerformance!.ImprovementPercentage = 0;
                }

                string? bestAssembly =
                    validResults.FirstOrDefault()?
                        .ThermalPerformance?.AssemblyName;

                double? lowestUValue =
                    validResults.FirstOrDefault()?
                        .ThermalPerformance?.UValue;

                // 7. Create export matching existing JSON importer
                var export = new ProjectWallExport
                {
                    ProjectName = document.Title,
                    ExportDate = DateTime.Now,
                    TotalPlacedWalls = walls.Count,
                    UniqueWallTypes = wallRecords.Count,

                    SuccessfulExtractions = wallRecords.Count(
                        record => record.Assembly != null),

                    FailedExtractions = wallRecords.Count(
                        record => record.Assembly == null),

                    BestPerformingAssembly = bestAssembly,
                    LowestUValue = lowestUValue,

                    WallTypes = wallRecords
                };

                // 8. Save project analysis JSON
                string exportDirectory = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.MyDocuments),
                    "SpecSynth_Exports");

                Directory.CreateDirectory(exportDirectory);

                string safeProjectName =
                    string.Join("_",
                        document.Title.Split(
                            Path.GetInvalidFileNameChars()));

                string filePath = Path.Combine(
                    exportDirectory,
                    $"{safeProjectName}_Performance_{DateTime.Now:yyyyMMdd_HHmmss}.json");

                string json = JsonSerializer.Serialize(
                    export,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    });

                File.WriteAllText(filePath, json);

                result = new ProjectAnalysisResult
                {
                    Success = true,
                    JsonFilePath = filePath,
                    TotalWalls = walls.Count,
                    UniqueWallTypes = wallRecords.Count,
                    SuccessfulExtractions = export.SuccessfulExtractions,
                    FailedExtractions = export.FailedExtractions,
                    ValidCalculations = wallRecords.Count(
                        record => record.ThermalPerformance?.IsValid == true),
                    InvalidCalculations = wallRecords.Count(
                        record => record.ThermalPerformance != null &&
                                  !record.ThermalPerformance.IsValid),
                    Message = "Project analysis completed successfully."
                };
            }
            catch (Exception ex)
            {
                result = ProjectAnalysisResult.Failed(ex.Message);
            }

            Complete(result);
        }

        private void Complete(ProjectAnalysisResult result)
        {
            Action<ProjectAnalysisResult>? callback = _completed;

            _completed = null;

            if (callback != null)
            {
                try
                {
                    callback(result);
                }
                catch
                {
                    // Prevent callback errors from escaping the Revit event.
                }
            }
        }

        public string GetName()
        {
            return "SpecSynth AI - Project Performance Analysis";
        }
    }

    public class ProjectAnalysisResult
    {
        public bool Success { get; set; }

        public string Message { get; set; } = "";

        public string JsonFilePath { get; set; } = "";

        public int TotalWalls { get; set; }

        public int UniqueWallTypes { get; set; }

        public int SuccessfulExtractions { get; set; }

        public int FailedExtractions { get; set; }

        public int ValidCalculations { get; set; }

        public int InvalidCalculations { get; set; }

        public static ProjectAnalysisResult Failed(string message)
        {
            return new ProjectAnalysisResult
            {
                Success = false,
                Message = message
            };
        }
    }

    // Export DTOs matching ProjectWallJsonImportService

    public class ProjectWallExport
    {
        public string ProjectName { get; set; } = "";

        public DateTime ExportDate { get; set; }

        public int TotalPlacedWalls { get; set; }

        public int UniqueWallTypes { get; set; }

        public int SuccessfulExtractions { get; set; }

        public int FailedExtractions { get; set; }

        public string? BestPerformingAssembly { get; set; }

        public double? LowestUValue { get; set; }

        public List<ProjectWallExportRecord> WallTypes { get; set; } = new();
    }

    public class ProjectWallExportRecord
    {
        public string WallTypeName { get; set; } = "";

        // Revit built-in WallType.Function
        public string WallFunction { get; set; } = "";

        public long WallTypeId { get; set; }

        public int InstanceCount { get; set; }

        public long RepresentativeWallId { get; set; }

        public List<long> InstanceIds { get; set; } = new();

        public ProjectWallExportAssembly? Assembly { get; set; }

        public WallComparisonResult? ThermalPerformance { get; set; }

        public string? ExtractionError { get; set; }
    }

    public class ProjectWallExportAssembly
    {
        public string AssemblyName { get; set; } = "";

        public List<ProjectWallExportLayer> Layers { get; set; } = new();
    }

    public class ProjectWallExportLayer
    {
        public string LayerName { get; set; } = "";

        public double ThicknessMm { get; set; }

        public double? ThermalConductivityWmK { get; set; }

        public int ConductivitySource { get; set; }
    }
}
