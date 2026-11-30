using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ClosedXML.Excel;
using Microsoft.VisualBasic;
using SpecSynthAI.Models;
using SpecSynthAI.Requirements;
using System;
using System.IO;
using System.Linq;

namespace SpecSynthAI.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class ExportThermalScheduleCommand : IExternalCommand
    {
        public Result Execute(
        ExternalCommandData commandData,
        ref string message,
        ElementSet elements)
        {
            try
            {
                Document doc =
                commandData.Application.ActiveUIDocument.Document;

            string catalogPath = Path.Combine(
                Path.GetDirectoryName(
                    typeof(ExportThermalScheduleCommand).Assembly.Location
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

                var rows = new System.Collections.Generic.List<object[]>();


                var wallTypes = new FilteredElementCollector(doc)
                    .OfClass(typeof(Wall))
                    .WhereElementIsNotElementType()
                    .Cast<Wall>()
                    .Select(wall => doc.GetElement(wall.GetTypeId()))
                    .OfType<WallType>()
                    .GroupBy(wallType => wallType.Id.Value)
                    .Select(group => group.First())
                    .ToList();

                foreach (WallType wallType in wallTypes)
                {
                    CompoundStructure? structure =
                        wallType.GetCompoundStructure();

                    if (structure == null)
                        continue;

                    var layers = structure.GetLayers();

                    for (int index = 0; index < layers.Count; index++)
                    {
                        CompoundStructureLayer layer = layers[index];

                        if (layer.Function != MaterialFunctionAssignment.Insulation)
                            continue;

                        Material? material =
                            doc.GetElement(layer.MaterialId) as Material;

                        string materialName =
                            material?.Name ?? "No material assigned";

                        double thicknessMm =
                            UnitUtils.ConvertFromInternalUnits(
                                layer.Width,
                                UnitTypeId.Millimeters
                            );

                        Product? product = null;

                        if (materialName == "SSAI_PIR_Insulation")
                        {
                            product = catalog.Products.Find(
                                p => p.ProductId == "MAGON_MASTER_BASIC_PIR_100"
                            );
                        }
                        else if (materialName == "SSAI_Demo_Insulation")
                        {
                            product = catalog.Products.Find(
                                p => p.ProductId == "DEMO_INSULATION_BOARD_100"
                            );
                        }

                        string thermalCheck = "CANNOT VERIFY";

                        if (product != null)
                        {
                            var requirement = new ProjectRequirement
                            {
                                RequirementId = "REQ-THERMAL-001",
                                PropertyName = "ThermalConductivity",
                                MaximumAllowedValue = 0.022,
                                Unit = "W/(m·K)",
                                Description =
                                    "Maximum permitted thermal conductivity"
                            };

                            thermalCheck =
                                ComplianceChecker.CheckThermalConductivity(
                                    product,
                                    requirement
                                );
                        }

                        rows.Add(new object[]
                        {
                        wallType.Name,
                        wallType.Id.Value,
                        wallType.UniqueId,
                        index,
                        layer.Function.ToString(),
                        materialName,
                        Math.Round(thicknessMm, 2),
                        product?.ProductId ?? "",
                        product?.Manufacturer ?? "",
                        product?.ProductName ?? "",
                        product?.ThicknessMm ?? 0,
                        product?.ThermalConductivityWmK ?? 0,
                        product?.CompressiveStrengthKPa ?? 0,
                        product?.ReactionToFire ?? "",
                        product?.VerificationStatus ?? "UNMAPPED",
                        thermalCheck
                        });
                    }
                }

                if (rows.Count == 0)
                {
                    TaskDialog.Show(
                        "SpecSynth AI",
                        "No insulation layers were found in the wall types."
                    );

                    return Result.Succeeded;
                }

                var dialog = new Autodesk.Revit.UI.FileSaveDialog(
                    "Excel Workbook (*.xlsx)|*.xlsx"
                );

                dialog.Title = "Export Thermal Insulation Data";
                dialog.InitialFileName = "SpecSynth_Thermal_Schedule.xlsx";

                if (dialog.Show() != ItemSelectionDialogResult.Confirmed)
                    return Result.Cancelled;

                string filePath =
                    ModelPathUtils.ConvertModelPathToUserVisiblePath(
                        dialog.GetSelectedModelPath()
                    );

                using var workbook = new XLWorkbook();

                var sheet = workbook.Worksheets.Add("Thermal Schedule");

                string[] headers =
                {
                "WallTypeName",
                "WallTypeId",
                "WallTypeUniqueId",
                "LayerIndex",
                "LayerFunction",
                "MaterialName",
                "LayerThickness_mm",
                "ProductId",
                "Manufacturer",
                "ProductName",
                "ProductThickness_mm",
                "ThermalConductivity_W_mK",
                "CompressiveStrength_kPa",
                "ReactionToFire",
                "VerificationStatus",
                "ThermalCheck"
            };

                for (int col = 0; col < headers.Length; col++)
                {
                    sheet.Cell(1, col + 1).Value = headers[col];
                }

                for (int row = 0; row < rows.Count; row++)
                {
                    for (int col = 0; col < headers.Length; col++)
                    {
                        object value = rows[row][col];

                        if (value is int integer)
                            sheet.Cell(row + 2, col + 1).Value = integer;
                        else if (value is long longValue)
                            sheet.Cell(row + 2, col + 1).Value = longValue;
                        else if (value is double doubleValue)
                            sheet.Cell(row + 2, col + 1).Value = doubleValue;
                        else
                            sheet.Cell(row + 2, col + 1).Value =
                                value?.ToString() ?? "";
                    }
                }

                var header = sheet.Range(
                    1, 1, 1, headers.Length
                );

                header.Style.Font.Bold = true;
                sheet.SheetView.FreezeRows(1);
                sheet.Columns().AdjustToContents();

                workbook.SaveAs(filePath);

                TaskDialog.Show(
                    "SpecSynth AI",
                    $"Thermal schedule exported successfully.\n\n" +
                    $"Wall types checked: {wallTypes.Count}\n" +
                    $"Insulation layers exported: {rows.Count}\n\n" +
                    $"File:\n{filePath}"
                );

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();

                TaskDialog.Show(
                    "SpecSynth AI",
                    $"Export failed:\n{ex.Message}"
                );

                return Result.Failed;
            }
        }
    }

}
