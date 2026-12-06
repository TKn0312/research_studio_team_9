using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SpecSynthAI.Services
{
    /// <summary>A material the Live Design Explorer can put in the chosen layer.</summary>
    public sealed record ExplorerMaterial(string Id, string Label, double? LambdaWmK, string Source);

    /// <summary>
    /// Live Design Explorer (ver2 Assistant, Optimise step): U-value of a picked wall while one layer's thickness
    /// or material changes. Uses the optimiser's own rule (OptimiseBaseline.ConservativeUValue: Rsi 0.13 + Σ d/λ + Rse 0.04,
    /// layers without a verified λ count as R = 0), which is also the formula of the generic Python engine,
    /// so a slider position gives the same U as the optimiser for the same layer and thickness.
    /// Generic materials are read from the optimiser's own file (no second copy of their λ). Nothing in Revit is changed.
    /// </summary>
    public static class LiveDesignExplorer
    {
        public const string CurrentId = "current";

        /// <summary>The generic engine's material file under ResearchProjectRoot (same file run_stage7_2_surrogate_nsga2.py reads).</summary>
        public static string GenericCataloguePath(string researchProjectRoot) =>
            Path.Combine(researchProjectRoot, "05_Research_Experiments", "01_Input_Data", "illustrative_material_catalogue.json");

        /// <summary>Reads the generic archetypes (label, λ). Carbon and cost in that file are synthetic and are not read.</summary>
        public static List<ExplorerMaterial> LoadGeneric(string path, out string problem)
        {
            problem = "";
            var list = new List<ExplorerMaterial>();
            try
            {
                if (!File.Exists(path)) { problem = "Generic insulation file not found: " + path; return list; }
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (JsonElement e in doc.RootElement.EnumerateArray())
                {
                    string id = e.TryGetProperty("material_id", out JsonElement i) ? i.GetString() ?? "" : "";
                    string label = e.TryGetProperty("label", out JsonElement l) ? l.GetString() ?? id : id;
                    double? lambda = e.TryGetProperty("lambda_W_mK", out JsonElement lam) && lam.ValueKind == JsonValueKind.Number ? lam.GetDouble() : null;
                    string status = e.TryGetProperty("source_status", out JsonElement s) ? s.GetString() ?? "" : "";
                    if (id == "" || lambda is not > 0) continue;
                    list.Add(new ExplorerMaterial(id, label, lambda, status == "" ? "generic archetype" : status.Replace('_', ' ')));
                }
            }
            catch (Exception ex)
            {
                problem = "Couldn't read the generic insulation file: " + ex.Message;
                list.Clear();
            }
            return list;
        }

        /// <summary>The wall's layers with layer <paramref name="order"/> set to <paramref name="mm"/> and λ <paramref name="lambda"/>.</summary>
        public static List<BaselineAssemblyLayer> WithLayer(IEnumerable<BaselineAssemblyLayer> layers, int order, double? lambda, double mm) =>
            layers.Select(l => l.LayerOrder == order
                ? new BaselineAssemblyLayer
                {
                    LayerOrder = l.LayerOrder, MaterialName = l.MaterialName, ThicknessMm = mm,
                    ThermalConductivityWmK = lambda, ConductivitySource = l.ConductivitySource
                }
                : l).ToList();

        /// <summary>U in W/m²K, or null when the chosen layer has no λ (the result would not mean anything).</summary>
        public static double? UValue(IEnumerable<BaselineAssemblyLayer> layers, int order, double? lambda, double mm)
        {
            if (lambda is not > 0 || mm < 0) return null;
            return OptimiseBaseline.ConservativeUValue(WithLayer(layers, order, lambda, mm));
        }

        /// <summary>Total wall thickness in mm with the chosen layer at <paramref name="mm"/>.</summary>
        public static double WallThickness(IEnumerable<BaselineAssemblyLayer> layers, int order, double mm) =>
            layers.Where(l => l.LayerOrder != order).Sum(l => Math.Max(0, l.ThicknessMm)) + mm;

        /// <summary>
        /// Smallest thickness (mm) of the chosen layer that reaches U ≤ <paramref name="maxU"/>; 0 when the other layers
        /// already reach it; null when λ is unknown or the limit is not positive.
        /// </summary>
        public static double? ThicknessForU(IEnumerable<BaselineAssemblyLayer> layers, int order, double? lambda, double maxU)
        {
            if (lambda is not > 0 || maxU <= 0) return null;
            double rFixed = 1.0 / OptimiseBaseline.ConservativeUValue(WithLayer(layers, order, lambda, 0))
                            - OptimiseBaseline.InternalSurfaceResistance - OptimiseBaseline.ExternalSurfaceResistance;
            double rNeeded = 1.0 / maxU - OptimiseBaseline.InternalSurfaceResistance - OptimiseBaseline.ExternalSurfaceResistance - rFixed;
            return rNeeded <= 0 ? 0 : rNeeded * lambda.Value * 1000.0;
        }
    }
}
