using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Models;
using SpecSynthAI.Requirements;
using SpecSynthAI.Events;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpecSynthAI.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class ApplyComplianceHeatmapCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            bool sessionStarted = false;

            try
            {
                UIDocument uiDoc =
                    commandData.Application.ActiveUIDocument;

                if (uiDoc == null)
                    return Result.Failed;

                Document doc = uiDoc.Document;
                View view = doc.ActiveView;

                if (view == null || view.IsTemplate)
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "Open a model view before applying the heatmap.");

                    return Result.Failed;
                }

                // Prevent duplicate heatmap sessions.
                if (ComplianceHeatmapSession.IsActive)
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "A Compliance Heatmap session is already active.\n\n" +
                        "Use Reset Compliance Heatmap before applying it again.");

                    return Result.Cancelled;
                }

                // Check for unfinished persistent recovery data.
                if (PersistentHeatmapRecoveryStore.TryGetRecoveryRecord(
                    doc, out _))
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "An unfinished heatmap recovery record already exists.\n\n" +
                        "Restore the previous heatmap before applying a new one.");

                    return Result.Cancelled;
                }

                // Locate product catalogue.
                string directory = Path.GetDirectoryName(
                    typeof(ApplyComplianceHeatmapCommand)
                        .Assembly.Location) ?? "";

                string cataloguePath =
                    Path.Combine(directory, "products.json");

                if (!File.Exists(cataloguePath))
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "Product catalogue not found:\n" + cataloguePath);

                    return Result.Failed;
                }

                ProductCatalog catalog =
                    ProductCatalog.Load(cataloguePath);

                // Load current project requirements.
                ProjectRequirement requirement =
                    ProjectRequirementsStore.LoadThermalConductivity();

                // Collect walls in the active view.
                List<Wall> walls = new FilteredElementCollector(
                        doc,
                        view.Id)
                    .OfClass(typeof(Wall))
                    .WhereElementIsNotElementType()
                    .Cast<Wall>()
                    .ToList();

                var results = new List<WallResult>();

                // Inspect insulation layers.
                foreach (Wall wall in walls)
                {
                    CompoundStructure? structure =
                        wall.WallType.GetCompoundStructure();

                    if (structure == null)
                        continue;

                    ComplianceVisualResult? overall = null;

                    foreach (CompoundStructureLayer layer
                        in structure.GetLayers())
                    {
                        if (layer.Function !=
                            MaterialFunctionAssignment.Insulation)
                        {
                            continue;
                        }

                        Material? material =
                            doc.GetElement(layer.MaterialId) as Material;

                        string materialName =
                            material?.Name ?? "";

                        double thicknessMm =
                            UnitUtils.ConvertFromInternalUnits(
                                layer.Width,
                                UnitTypeId.Millimeters);

                        Product? product =
                            catalog.FindByRevitMaterialName(
                                materialName);

                        string thickness =
                            ProductCatalog.CheckThicknessMatch(
                                product,
                                thicknessMm);

                        string thermal = product == null
                            ? "CANNOT VERIFY"
                            : ComplianceChecker.CheckThermalConductivity(
                                product,
                                requirement);

                        ComplianceVisualResult layerResult =
                            ComplianceVisualStatusClassifier.Classify(
                                product,
                                thickness,
                                thermal);

                        if (overall == null ||
                            Priority(layerResult.Status) >
                            Priority(overall.Status))
                        {
                            overall = layerResult;
                        }
                    }

                    if (overall != null)
                    {
                        results.Add(
                            new WallResult(wall, overall));
                    }
                }

                if (results.Count == 0)
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "No walls with insulation layers were found " +
                        "in the active view.");

                    return Result.Succeeded;
                }

                // Find solid fill pattern.
                FillPatternElement? solidFill =
                    new FilteredElementCollector(doc)
                        .OfClass(typeof(FillPatternElement))
                        .Cast<FillPatternElement>()
                        .FirstOrDefault(
                            x => x.GetFillPattern().IsSolidFill);

                int pass = 0;
                int fail = 0;
                int warning = 0;
                int cannotVerify = 0;

                // Start in-memory recovery session.
                ComplianceHeatmapSession.BeginSession(
                    doc,
                    view);

                sessionStarted = true;

                using (Transaction tx = new Transaction(
                    doc,
                    "SpecSynth AI - Apply Compliance Heatmap"))
                {
                    tx.Start();

                    // STEP 1:
                    // Create persistent recovery snapshot BEFORE
                    // modifying any element graphics.
                    PersistentHeatmapRecoveryStore.CreateRecoverySnapshot(
                        doc,
                        view,
                        results.Select(x => x.Wall.Id));

                    // STEP 2:
                    // Apply heatmap graphics.
                    foreach (WallResult item in results)
                    {
                        // Preserve in-memory recovery as fallback.
                        ComplianceHeatmapSession.SaveOriginalOverride(
                            view,
                            item.Wall.Id);

                        Color colour =
                            ColourFor(item.Result.Status);

                        OverrideGraphicSettings ogs =
                            new OverrideGraphicSettings();

                        ogs.SetProjectionLineColor(colour);
                        ogs.SetCutLineColor(colour);
                        ogs.SetSurfaceTransparency(35);

                        if (solidFill != null)
                        {
                            ogs.SetSurfaceForegroundPatternId(
                                solidFill.Id);

                            ogs.SetSurfaceForegroundPatternColor(
                                colour);

                            ogs.SetSurfaceForegroundPatternVisible(
                                true);

                            ogs.SetCutForegroundPatternId(
                                solidFill.Id);

                            ogs.SetCutForegroundPatternColor(
                                colour);

                            ogs.SetCutForegroundPatternVisible(
                                true);
                        }

                        view.SetElementOverrides(
                            item.Wall.Id,
                            ogs);

                        // Count compliance results.
                        switch (item.Result.Status)
                        {
                            case ComplianceVisualStatus.Pass:
                                pass++;
                                break;

                            case ComplianceVisualStatus.Fail:
                                fail++;
                                break;

                            case ComplianceVisualStatus.Warning:
                                warning++;
                                break;

                            default:
                                cannotVerify++;
                                break;
                        }
                    }

                    tx.Commit();
                }

                // STEP 3:
                // Start monitoring Revit element selection.
                ComplianceSelectionHandler.Start(
                    commandData.Application);

                // STEP 4:
                // Update recovery indicator.
                ComplianceModePaneProvider.UpdateRecoveryState(
                    true);

                // STEP 5:
                // Update Compliance Mode panel.
                ComplianceModePaneProvider.UpdateState(
                    true,
                    pass,
                    fail,
                    warning,
                    cannotVerify,
                    view.Name);

                TaskDialog.Show(
                    "SpecSynth AI - Spatial Compliance Heatmap",

                    "Compliance Heatmap Mode is now active.\n\n" +

                    $"Walls visualised: {results.Count}\n" +
                    $"PASS (Green): {pass}\n" +
                    $"FAIL (Red): {fail}\n" +
                    $"WARNING (Amber): {warning}\n" +
                    $"CANNOT VERIFY (Blue): {cannotVerify}\n\n" +

                    "Maximum thermal conductivity: " +
                    $"{requirement.MaximumAllowedValue:0.###} " +
                    $"{requirement.Unit}\n\n" +

                    "Original graphics have been saved in the model " +
                    "for recovery.\n\n" +

                    "Select a heatmapped wall to inspect its properties.\n\n" +

                    "Use Reset Compliance Heatmap to restore " +
                    "the original graphics.");

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                if (sessionStarted)
                {
                    ComplianceHeatmapSession.EndSession();
                }

                message = ex.ToString();

                TaskDialog.Show(
                    "SpecSynth AI",
                    "Heatmap failed:\n\n" + ex.Message);

                return Result.Failed;
            }
        }

        private static int Priority(
            ComplianceVisualStatus status)
        {
            return status switch
            {
                ComplianceVisualStatus.Pass => 1,
                ComplianceVisualStatus.Information => 2,
                ComplianceVisualStatus.Warning => 3,
                ComplianceVisualStatus.Fail => 4,
                _ => 0
            };
        }

        private static Color ColourFor(
            ComplianceVisualStatus status)
        {
            return status switch
            {
                ComplianceVisualStatus.Pass =>
                    new Color(46, 160, 90),

                ComplianceVisualStatus.Fail =>
                    new Color(220, 53, 69),

                ComplianceVisualStatus.Warning =>
                    new Color(245, 166, 35),

                ComplianceVisualStatus.Information =>
                    new Color(52, 120, 190),

                _ => new Color(150, 150, 150)
            };
        }

        private class WallResult
        {
            public Wall Wall { get; }

            public ComplianceVisualResult Result { get; }

            public WallResult(
                Wall wall,
                ComplianceVisualResult result)
            {
                Wall = wall;
                Result = result;
            }
        }
    }
}