using Autodesk.Revit.DB;
using SpecSynthAI.Models;
using SpecSynthAI.Requirements;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpecSynthAI.Services
{
    public static class ComplianceInspectionService
    {
        public static WallInspectionData InspectWall(
            Document document,
            ElementId elementId)
        {
            if (document == null)
                throw new ArgumentNullException(nameof(document));

            Element element = document.GetElement(elementId);

            if (element is not Wall wall)
            {
                return new WallInspectionData
                {
                    ElementId = elementId.ToString(),
                    Message = "Selected element is not a wall.",
                    ComplianceStatus = ComplianceVisualStatus.Information,
                    ComplianceStatusLabel = "CANNOT VERIFY",
                    ComplianceExplanation = "The selected element is not a wall."
                };
            }

            var inspection = new WallInspectionData
            {
                ElementId = wall.Id.ToString(),
                WallName = wall.Name,
                WallTypeName = wall.WallType.Name
            };

            string assemblyDirectory =
                Path.GetDirectoryName(
                    typeof(ComplianceInspectionService).Assembly.Location) ?? "";

            string cataloguePath =
                Path.Combine(assemblyDirectory, "products.json");

            if (!File.Exists(cataloguePath))
            {
                inspection.Message =
                    "Product catalogue was not found.";

                SetCannotVerify(
                    inspection,
                    "The product catalogue is unavailable. Compliance cannot be assessed.");

                return inspection;
            }

            ProductCatalog catalog =
                ProductCatalog.Load(cataloguePath);

            inspection.ProductsLoaded = catalog.Products.Count;

            ProjectRequirement requirement =
                ProjectRequirementsStore.LoadThermalConductivity();

            inspection.MaximumThermalConductivity =
                requirement.MaximumAllowedValue;

            inspection.ThermalUnit = requirement.Unit;

            CompoundStructure? structure =
                wall.WallType.GetCompoundStructure();

            if (structure == null)
            {
                inspection.Message =
                    "The selected wall has no compound structure.";

                SetCannotVerify(
                    inspection,
                    "The wall has no compound structure to inspect.");

                return inspection;
            }

            foreach (CompoundStructureLayer layer in structure.GetLayers())
            {
                if (layer.Function !=
                    MaterialFunctionAssignment.Insulation)
                {
                    continue;
                }

                Material? material =
                    document.GetElement(layer.MaterialId) as Material;

                string materialName =
                    material?.Name ?? "No material assigned";

                double thicknessMm =
                    UnitUtils.ConvertFromInternalUnits(
                        layer.Width,
                        UnitTypeId.Millimeters);

                Product? product =
                    catalog.FindByRevitMaterialName(materialName);

                string thicknessMatch =
                    ProductCatalog.CheckThicknessMatch(
                        product,
                        thicknessMm);

                string thermalResult =
                    product == null
                        ? "CANNOT VERIFY"
                        : ComplianceChecker.CheckThermalConductivity(
                            product,
                            requirement);

                // Use the existing classifier.
                ComplianceVisualResult visualResult =
                    ComplianceVisualStatusClassifier.Classify(
                        product,
                        thicknessMatch,
                        thermalResult);

                var layerData = new InsulationLayerInspectionData
                {
                    MaterialName = materialName,

                    InstalledThicknessMm = thicknessMm,

                    ProductMapping = product == null
                        ? "UNMAPPED"
                        : product.ProductId,

                    ThicknessMatch = thicknessMatch,

                    ThermalResult = thermalResult,

                    Manufacturer =
                        product?.Manufacturer ?? "Not available",

                    ProductName =
                        product?.ProductName ?? "Not available",

                    ProductId =
                        product?.ProductId ?? "Not available",

                    VerificationStatus =
                        product?.VerificationStatus ?? "UNMAPPED",

                    CatalogueThicknessMm =
                        product?.ThicknessMm,

                    ThermalConductivityWmK =
                        product?.ThermalConductivityWmK,

                    AvailableThicknesses =
                        product?.AvailableThicknessesMm == null ||
                        product.AvailableThicknessesMm.Count == 0
                            ? "Not documented"
                            : string.Join(
                                ", ",
                                product.AvailableThicknessesMm),

                    SourceDocument =
                        product?.SourceDocument ?? "",

                    SourceUrl =
                        product?.SourceUrl ?? "",

                    ComplianceStatus =
                        visualResult.Status,

                    ComplianceStatusLabel =
                        visualResult.Label,

                    ComplianceExplanation =
                        visualResult.Explanation
                };

                inspection.InsulationLayers.Add(layerData);
            }

            if (inspection.InsulationLayers.Count == 0)
            {
                inspection.Message =
                    "No insulation layers were identified in this wall.";

                SetCannotVerify(
                    inspection,
                    "No insulation layers were identified. The current compliance checks cannot assess this wall.");

                return inspection;
            }

            CalculateOverallStatus(inspection);

            inspection.Message =
                "Wall inspection completed.";

            return inspection;
        }

        private static void CalculateOverallStatus(
            WallInspectionData inspection)
        {
            InsulationLayerInspectionData? worstLayer =
                inspection.InsulationLayers
                    .OrderByDescending(
                        layer => Priority(layer.ComplianceStatus))
                    .FirstOrDefault();

            if (worstLayer == null)
            {
                SetCannotVerify(
                    inspection,
                    "No insulation layer data is available.");

                return;
            }

            inspection.ComplianceStatus =
                worstLayer.ComplianceStatus;

            inspection.ComplianceStatusLabel =
                worstLayer.ComplianceStatusLabel;

            inspection.ComplianceExplanation =
                worstLayer.ComplianceExplanation;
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

        private static void SetCannotVerify(
            WallInspectionData inspection,
            string explanation)
        {
            inspection.ComplianceStatus =
                ComplianceVisualStatus.Information;

            inspection.ComplianceStatusLabel =
                "CANNOT VERIFY";

            inspection.ComplianceExplanation =
                explanation;
        }
    }

    public class WallInspectionData
    {
        public string ElementId { get; set; } = "";

        public string WallName { get; set; } = "";

        public string WallTypeName { get; set; } = "";

        public int ProductsLoaded { get; set; }

        public double MaximumThermalConductivity { get; set; }

        public string ThermalUnit { get; set; } = "";

        public string Message { get; set; } = "";

        public ComplianceVisualStatus ComplianceStatus { get; set; }
            = ComplianceVisualStatus.Information;

        public string ComplianceStatusLabel { get; set; }
            = "CANNOT VERIFY";

        public string ComplianceExplanation { get; set; } = "";

        public List<InsulationLayerInspectionData>
            InsulationLayers
        { get; set; } = new();
    }

    public class InsulationLayerInspectionData
    {
        public string MaterialName { get; set; } = "";

        public double InstalledThicknessMm { get; set; }

        public string ProductMapping { get; set; } = "";

        public string ThicknessMatch { get; set; } = "";

        public string ThermalResult { get; set; } = "";

        public string Manufacturer { get; set; } = "";

        public string ProductName { get; set; } = "";

        public string ProductId { get; set; } = "";

        public string VerificationStatus { get; set; } = "";

        public double? CatalogueThicknessMm { get; set; }

        public double? ThermalConductivityWmK { get; set; }

        public string AvailableThicknesses { get; set; } = "";

        public string SourceDocument { get; set; } = "";

        public string SourceUrl { get; set; } = "";

        public ComplianceVisualStatus ComplianceStatus { get; set; }
            = ComplianceVisualStatus.Information;

        public string ComplianceStatusLabel { get; set; }
            = "CANNOT VERIFY";

        public string ComplianceExplanation { get; set; } = "";
    }
}