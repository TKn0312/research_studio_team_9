using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Events;

using System;
using System.Collections.Generic;
using System.Linq;

using ThermalEngine.Configuration;
using ThermalEngine.Models;
using ThermalEngine.Services;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Shared rules for turning a picked Revit wall into an optimisation baseline: the wall's U-value,
    /// which layer to replace, and the wall exactly as sent to the Python engine.
    /// Used by the Performance pane's OPTIMISE tab and by the ver2 Assistant's Optimise step, so both give the same run.
    /// No conductivity is ever filled in: layers without a verified λ count as R = 0 (a conservative U-value).
    /// </summary>
    public static class OptimiseBaseline
    {
        // Same 1D method and wall surface resistances as the thermal engine (Rsi 0.13, Rse 0.04).
        public const double InternalSurfaceResistance = 0.13;
        public const double ExternalSurfaceResistance = 0.04;

        private static readonly string[] InsulationWords =
            { "insul", "pir", "pur", "eps", "xps", "mineral wool", "rock wool", "rockwool", "glass wool", "wood fibre", "wood fiber", "cellulose", "phenolic" };

        /// <summary>The picked wall as a baseline, with its U-value from the thermal engine (null = cannot verify).</summary>
        public static BaselineAssemblyContext FromSelection(PerformanceWallSelectionResult result, out double? uValue)
        {
            var layers = result.Assembly?.Layers ?? new List<ThermalLayer>();
            uValue = null;
            try
            {
                ThermalCalculationResult calc = new ThermalCalculator().CalculateAssembly(layers, HeatFlowDirection.Horizontal);
                if (calc.IsValid) uValue = calc.UValue;
            }
            catch
            {
                uValue = null;
            }
            return FromLayers(result, uValue);
        }

        public static BaselineAssemblyContext FromLayers(PerformanceWallSelectionResult result, double? uValue)
        {
            var layers = result.Assembly?.Layers ?? new List<ThermalLayer>();
            return new BaselineAssemblyContext
            {
                AssemblyId = string.IsNullOrWhiteSpace(result.WallId) ? result.WallTypeId : result.WallId,
                AssemblyName = result.WallTypeName,
                UValueWm2K = uValue,
                TotalThicknessMm = layers.Sum(layer => layer.ThicknessMm),
                Layers = layers.Select((layer, index) => new BaselineAssemblyLayer
                {
                    LayerOrder = index + 1,
                    MaterialName = layer.LayerName,
                    ThicknessMm = layer.ThicknessMm,
                    ThermalConductivityWmK = layer.ThermalConductivityWmK,
                    ConductivitySource = layer.ConductivitySource.ToString()
                }).ToList()
            };
        }

        /// <summary>
        /// Picks the layer most likely meant to be optimised: 1) an insulation layer, 2) a stud / cavity / frame layer,
        /// 3) an air layer with a thickness, 4) the layer with the lowest known λ, 5) the thickest layer. 0 mm layers are never picked.
        /// </summary>
        public static (int? order, string? reason) RecommendLayer(IEnumerable<BaselineAssemblyLayer> all)
        {
            var layers = all.Where(l => l.ThicknessMm > 0).ToList();
            if (layers.Count == 0) return (null, null);

            bool Has(BaselineAssemblyLayer l, params string[] words) =>
                words.Any(w => l.MaterialName.Contains(w, StringComparison.OrdinalIgnoreCase));

            var pick = layers.FirstOrDefault(l => Has(l, InsulationWords));
            if (pick != null) return (pick.LayerOrder, $"'{pick.MaterialName}' is the insulation layer.");

            pick = layers.FirstOrDefault(l => Has(l, "stud", "cavity", "frame", "framing", "batt"));
            if (pick != null) return (pick.LayerOrder, $"'{pick.MaterialName}' is the stud / cavity zone, where insulation goes in a framed wall.");

            pick = layers.Where(l => Has(l, "air")).OrderByDescending(l => l.ThicknessMm).FirstOrDefault();
            if (pick != null) return (pick.LayerOrder, $"'{pick.MaterialName}' is an air gap that could take insulation.");

            pick = layers.Where(l => l.ThermalConductivityWmK is > 0).OrderBy(l => l.ThermalConductivityWmK).FirstOrDefault();
            if (pick != null) return (pick.LayerOrder, $"'{pick.MaterialName}' has the lowest λ, so it is the main thermal layer.");

            pick = layers.OrderByDescending(l => l.ThicknessMm).First();
            return (pick.LayerOrder, $"'{pick.MaterialName}' is the thickest layer.");
        }

        /// <summary>True when the chosen layer is the wall's only layer with a thickness (the whole wall gets replaced).</summary>
        /// <summary>
        /// True when the wall has a layer insulation can go in: an insulation layer, a stud / cavity zone or an air gap
        /// (the first three rules of <see cref="RecommendLayer"/>). False for a solid block, concrete or brick wall.
        /// </summary>
        public static bool HasInsulationZone(IEnumerable<BaselineAssemblyLayer> all)
        {
            static bool Has(BaselineAssemblyLayer l, params string[] words) =>
                words.Any(w => l.MaterialName.Contains(w, StringComparison.OrdinalIgnoreCase));
            return all.Where(l => l.ThicknessMm > 0)
                .Any(l => Has(l, InsulationWords) || Has(l, "stud", "cavity", "frame", "framing", "batt") || Has(l, "air"));
        }

        public static bool IsOnlyLayer(BaselineAssemblyContext wall, int order) =>
            !wall.Layers.Any(l => l.LayerOrder != order && l.ThicknessMm > 0);

        /// <summary>U-value from the layers with a verified λ only (others R = 0): an upper bound on the true U.</summary>
        public static double ConservativeUValue(IEnumerable<BaselineAssemblyLayer> layers)
        {
            double r = layers
                .Where(l => l.ThicknessMm > 0 && l.ThermalConductivityWmK is > 0 && !l.ThermalResistanceExcluded)
                .Sum(l => l.ThicknessMm / 1000.0 / l.ThermalConductivityWmK!.Value);
            return 1.0 / (InternalSurfaceResistance + r + ExternalSurfaceResistance);
        }

        /// <summary>
        /// The wall as sent to the optimiser. 0 mm layers are left out (no thermal resistance). With
        /// <paramref name="keepUnknown"/>, fixed layers without a verified λ keep their thickness and are flagged
        /// thermal_resistance_excluded (R = 0). No conductivity is ever filled in.
        /// </summary>
        public static BaselineAssemblyContext BuildThermalBaseline(BaselineAssemblyContext source, int replaceableOrder, bool keepUnknown)
        {
            var replaceable = source.Layers.FirstOrDefault(l => l.LayerOrder == replaceableOrder)
                ?? throw new InvalidOperationException("Choose the wall layer the optimiser may replace.");
            if (replaceable.ThicknessMm <= 0)
                throw new InvalidOperationException(
                    $"'{replaceable.MaterialName}' is 0 mm thick in Revit (a membrane or empty layer). Choose a layer with a thickness.");

            var layers = source.Layers
                .Where(l => l.ThicknessMm > 0)
                .Select(l => new BaselineAssemblyLayer
                {
                    LayerOrder = l.LayerOrder,
                    MaterialName = l.MaterialName,
                    ThicknessMm = l.ThicknessMm,
                    ThermalConductivityWmK = l.ThermalConductivityWmK,
                    ConductivitySource = l.ConductivitySource,
                    // The replaceable layer is swapped out, so an unknown λ there never blocks a run.
                    ThermalResistanceExcluded = l.ThermalConductivityWmK is not > 0 &&
                                                (keepUnknown || l.LayerOrder == replaceableOrder)
                })
                .ToList();

            bool anyExcluded = layers.Any(l => l.ThermalResistanceExcluded);
            bool allResolved = layers.All(l => l.ThermalResistanceExcluded || l.ThermalConductivityWmK is > 0);
            // A wall the engine could fully calculate keeps its own U-value; otherwise use the conservative one,
            // calculated from exactly the layers that are sent, so the engine's reconstruction check matches.
            double? u = source.UValueWm2K.HasValue && !anyExcluded
                ? source.UValueWm2K
                : allResolved ? ConservativeUValue(layers) : null;

            return new BaselineAssemblyContext
            {
                AssemblyId = source.AssemblyId,
                AssemblyName = source.AssemblyName,
                UValueWm2K = u,
                TotalThicknessMm = layers.Sum(l => l.ThicknessMm),
                ReplaceableLayerOrder = replaceableOrder,
                Layers = layers
            };
        }
    }
}
