using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System.IO;
using SpecSynthAI.Models;
using System;
using SpecSynthAI.Requirements;

namespace SpecSynthAI.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class InspectElementCommand : IExternalCommand
    {
        public Result Execute(
        ExternalCommandData commandData,
        ref string message,
        ElementSet elements)
        {
            string catalogPath = Path.Combine(
    Path.GetDirectoryName(
        typeof(InspectElementCommand).Assembly.Location
    )!,
    "products.json"
);

            if (!File.Exists(catalogPath))
            {
                TaskDialog.Show(
                    "SpecSynth AI",
                    $"Product catalogue not found:\n{catalogPath}"
                );

                return Result.Failed;
            }

            ProductCatalog catalog = ProductCatalog.Load(catalogPath);

            TaskDialog.Show(
                "SpecSynth AI",
                $"Products loaded: {catalog.Products.Count}"
            );
            UIDocument uiDoc = commandData.Application.ActiveUIDocument;

            try
            {
                Reference pickedReference = uiDoc.Selection.PickObject(
                    ObjectType.Element,
                    "Select a wall to inspect."
                );

                Element element = uiDoc.Document.GetElement(pickedReference);

                if (element is not Wall wall)
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "Please select a wall."
                    );

                    return Result.Cancelled;
                }

                WallType wallType = wall.WallType;
                CompoundStructure structure = wallType.GetCompoundStructure();

                if (structure == null)
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "This wall has no compound structure."
                    );

                    return Result.Failed;
                }

                string report =
                        "--- INSULATION INSPECTION ---\n\n" +
                        "Description: Inspects the selected wall's insulation layer " +
                        "and identifies its mapped manufacturer product.\n\n" +
                        $"Wall Type: {wallType.Name}\n\n";

                bool insulationFound = false;

                foreach (CompoundStructureLayer layer in structure.GetLayers())
                {
                    if (layer.Function != MaterialFunctionAssignment.Insulation)
                    {
                        continue;
                    }

                    Material material = uiDoc.Document.GetElement(
                        layer.MaterialId
                    ) as Material;

                    string materialName = material?.Name ?? "No material assigned";

                    Product? matchedProduct = null;

                    if (materialName == "SSAI_PIR_Insulation")
                    {
                        matchedProduct = catalog.Products.Find(
                            product => product.ProductId == "MAGON_MASTER_BASIC_PIR_100"
                        );
                    }
                    else if (materialName == "SSAI_Demo_Insulation")
                    {
                        matchedProduct = catalog.Products.Find(
                            product => product.ProductId == "DEMO_INSULATION_BOARD_100"
                        );
                    }

                    double thicknessMm = UnitUtils.ConvertFromInternalUnits(
                        layer.Width,
                        UnitTypeId.Millimeters
                    );

                    report +=
                        $"Insulation Material: {materialName}\n" +
                        $"Function: {layer.Function}\n" +
                        $"Thickness: {thicknessMm:F1} mm\n";

                    if (matchedProduct != null)
                    {
                        ProjectRequirement requirement = new ProjectRequirement
                        {
                            RequirementId = "REQ-THERMAL-001",
                            PropertyName = "ThermalConductivity",
                            MaximumAllowedValue = 0.022,
                            Unit = "W/(m·K)",
                            Description = "Maximum permitted thermal conductivity"
                        };

                        string complianceResult = ComplianceChecker.CheckThermalConductivity(
                            matchedProduct,
                            requirement
                        );
                        report +=
                            "\n--- MATCHED MANUFACTURER PRODUCT ---\n" +
                            $"Manufacturer: {matchedProduct.Manufacturer}\n" +
                            $"Product: {matchedProduct.ProductName}\n" +
                            $"Product ID: {matchedProduct.ProductId}\n" +
                            $"Product Thickness: {matchedProduct.ThicknessMm:F1} mm\n" +
                            $"Thermal Conductivity: {matchedProduct.ThermalConductivityWmK:F3} W/(m·K)\n\n" +

                            "--- COMPLIANCE CHECK ---\n\n" +
                            $"Requirement: {requirement.Description}\n" +
                            $"Maximum Allowed: {requirement.MaximumAllowedValue:F3} {requirement.Unit}\n" +
                            $"Product Value: {matchedProduct.ThermalConductivityWmK:F3} {requirement.Unit}\n\n" +

                            $"*** COMPLIANCE RESULT: {complianceResult} ***\n\n";
                    }
                    else
                    {
                        report += "\nNo matching manufacturer product found.\n";
                    }

                    report += "\n";

                    insulationFound = true;

                }

                if (!insulationFound)
                {
                    report += "No insulation layer was identified.";
                }

                TaskDialog.Show("SpecSynth AI - Insulation Inspection", report);

                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

}