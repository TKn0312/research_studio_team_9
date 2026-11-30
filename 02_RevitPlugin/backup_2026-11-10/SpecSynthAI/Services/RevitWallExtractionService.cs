using Autodesk.Revit.DB;

using SpecSynthAI.Models;

using ThermalEngine.Models;

namespace SpecSynthAI.Services;

public class RevitWallExtractionService
{
    /// <summary>
    /// Extracts all construction layers from a Revit wall
    /// and converts them into a ThermalEngine WallAssembly.
    /// </summary>
    public WallAssembly ExtractAssembly(
        Document document,
        Wall wall,
        ProductCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(wall);
        ArgumentNullException.ThrowIfNull(catalog);

        // STEP 1: Retrieve the wall type.
        WallType wallType = wall.WallType;

        // STEP 2: Retrieve its compound structure.
        CompoundStructure? structure =
            wallType.GetCompoundStructure();

        if (structure == null)
        {
            throw new InvalidOperationException(
                $"Wall type '{wallType.Name}' has no compound structure.");
        }

        // STEP 3: Retrieve every construction layer.
        IList<CompoundStructureLayer> revitLayers =
            structure.GetLayers();

        var thermalLayers = new List<ThermalLayer>();

        // STEP 4: Process every construction layer.
        for (int index = 0; index < revitLayers.Count; index++)
        {
            CompoundStructureLayer revitLayer =
                revitLayers[index];

            // Retrieve the Revit material.
            Material? material =
                document.GetElement(revitLayer.MaterialId) as Material;

            string materialName =
                material?.Name ??
                $"Unassigned Material - Layer {index + 1}";

            // Convert thickness from Revit internal feet to mm.
            double thicknessMm =
                UnitUtils.ConvertFromInternalUnits(
                    revitLayer.Width,
                    UnitTypeId.Millimeters);

            // STEP 5: Initialise thermal information.
            double? conductivity = null;

            ConductivitySource conductivitySource =
                ConductivitySource.Unknown;

            // STEP 6: Try verified manufacturer product first.
            Product? product = material == null
                ? null
                : catalog.FindByRevitMaterialName(materialName);

            if (product != null &&
                string.Equals(
                    product.VerificationStatus,
                    "verified",
                    StringComparison.OrdinalIgnoreCase) &&
                product.ThermalConductivityWmK.HasValue &&
                double.IsFinite(
                    product.ThermalConductivityWmK.Value) &&
                product.ThermalConductivityWmK.Value > 0)
            {
                conductivity =
                    product.ThermalConductivityWmK.Value;

                conductivitySource =
                    ConductivitySource.VerifiedManufacturerProduct;
            }

            // STEP 7: If manufacturer data is unavailable,
            // try the Revit thermal material asset.
            if (!conductivity.HasValue && material != null)
            {
                double? revitConductivity =
                    GetRevitThermalConductivity(
                        document,
                        material);

                if (revitConductivity.HasValue)
                {
                    conductivity = revitConductivity.Value;

                    conductivitySource =
                        ConductivitySource.RevitThermalAsset;
                }
            }

            // STEP 8: Create the ThermalEngine layer.
            thermalLayers.Add(new ThermalLayer
            {
                LayerName = materialName,

                ThicknessMm = thicknessMm,

                ThermalConductivityWmK = conductivity,

                ConductivitySource = conductivitySource
            });
        }

        // STEP 9: Return the complete wall assembly.
        return new WallAssembly
        {
            AssemblyName =
                $"{wallType.Name} - Revit Wall ID {wall.Id.Value}",

            Layers = thermalLayers
        };
    }

    /// <summary>
    /// Retrieves thermal conductivity from a Revit material's
    /// thermal asset and converts it into W/(m·K).
    /// </summary>
    private static double? GetRevitThermalConductivity(
        Document document,
        Material material)
    {
        // STEP 1: Check whether a thermal asset is assigned.
        ElementId thermalAssetId = material.ThermalAssetId;

        if (thermalAssetId == ElementId.InvalidElementId)
        {
            return null;
        }

        // STEP 2: Retrieve the thermal property set.
        PropertySetElement? thermalPropertySet =
            document.GetElement(thermalAssetId) as PropertySetElement;

        if (thermalPropertySet == null)
        {
            return null;
        }

        // STEP 3: Retrieve the thermal asset.
        using ThermalAsset thermalAsset =
            thermalPropertySet.GetThermalAsset();

        if (!thermalAsset.IsValidObject)
        {
            return null;
        }

        // STEP 4: Only process solid materials.
        if (thermalAsset.ThermalMaterialType != ThermalMaterialType.Solid)
        {
            return null;
        }

        // STEP 5: Retrieve conductivity in Revit internal units.
        double conductivityInternal =
            thermalAsset.ThermalConductivity;

        // STEP 6: Validate the value.
        if (!double.IsFinite(conductivityInternal) ||
            conductivityInternal <= 0)
        {
            return null;
        }

        // STEP 7: Convert to W/(m·K).
        double conductivityWmK =
            UnitUtils.ConvertFromInternalUnits(
                conductivityInternal,
                UnitTypeId.WattsPerMeterKelvin);

        if (!double.IsFinite(conductivityWmK) ||
            conductivityWmK <= 0)
        {
            return null;
        }

        return conductivityWmK;
    }
}