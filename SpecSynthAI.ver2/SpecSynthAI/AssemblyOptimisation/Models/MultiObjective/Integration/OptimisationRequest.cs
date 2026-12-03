using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration
{
    /// <summary>
    /// Execution modes understood by the Python engines.
    /// </summary>
    public static class OptimisationEngineModes
    {
        /// <summary>Stage 9.10 assembly-aware NSGA-II over synthetic insulation archetypes
        /// (05_Research_Experiments\04_Integration\run_optimisation.py).</summary>
        public const string Stage910 = "stage9_10_revit_assembly_aware";

        /// <summary>Exact evaluation of declared catalogue product variants
        /// (05_Catalogue_Optimisation_Integration\02_Scripts\run_catalogue_discrete_optimisation.py).</summary>
        public const string Catalogue = "catalogue_discrete_variants_v1";

        /// <summary>Earlier demonstration mode. Kept only so saved runs can still be read.</summary>
        public const string LegacyStage72 = "controlled_stage7_2";

        public static bool IsRunnable(string? mode) => mode == Stage910 || mode == Catalogue;

        public static bool IsKnown(string? mode) => IsRunnable(mode) || mode == LegacyStage72;

        public static string Label(string? mode) => mode switch
        {
            Catalogue => "CATALOGUE",
            Stage910 => "STAGE 9.10",
            LegacyStage72 => "STAGE 7.2",
            _ => "UNKNOWN ENGINE"
        };
    }

    public sealed class OptimisationRequest
    {
        [JsonPropertyName("schema_version")]
        public string SchemaVersion { get; set; } = "1.0.0";

        [JsonPropertyName("request_id")]
        public string RequestId { get; set; } = Guid.NewGuid().ToString("N");

        [JsonPropertyName("project")]
        public ProjectContext Project { get; set; } = new();

        /// <summary>The selected Revit wall. Required by both runnable engines.</summary>
        [JsonPropertyName("baseline_assembly")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public BaselineAssemblyContext? BaselineAssembly { get; set; }

        [JsonPropertyName("optimisation")]
        public OptimisationSettings Optimisation { get; set; } = new();

        [JsonPropertyName("execution")]
        public ExecutionSettings Execution { get; set; } = new();
    }

    public sealed class ProjectContext
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = string.Empty;

        [JsonPropertyName("project_name")]
        public string ProjectName { get; set; } = string.Empty;
    }

    public sealed class BaselineAssemblyContext
    {
        [JsonPropertyName("assembly_id")]
        public string AssemblyId { get; set; } = string.Empty;

        [JsonPropertyName("assembly_name")]
        public string AssemblyName { get; set; } = string.Empty;

        /// <summary>U-value of the wall as calculated in Revit (the comparison baseline).</summary>
        [JsonPropertyName("u_value_w_m2k")]
        public double? UValueWm2K { get; set; }

        [JsonPropertyName("total_thickness_mm")]
        public double? TotalThicknessMm { get; set; }

        /// <summary>One-based layer_order of the layer the optimiser may replace.</summary>
        [JsonPropertyName("replaceable_layer_order")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? ReplaceableLayerOrder { get; set; }

        [JsonPropertyName("layers")]
        public List<BaselineAssemblyLayer> Layers { get; set; } = new();
    }

    public sealed class BaselineAssemblyLayer
    {
        [JsonPropertyName("layer_order")]
        public int LayerOrder { get; set; }

        [JsonPropertyName("material_name")]
        public string MaterialName { get; set; } = string.Empty;

        [JsonPropertyName("thickness_mm")]
        public double ThicknessMm { get; set; }

        [JsonPropertyName("thermal_conductivity_w_mk")]
        public double? ThermalConductivityWmK { get; set; }

        [JsonPropertyName("conductivity_source")]
        public string ConductivitySource { get; set; } = string.Empty;

        /// <summary>
        /// True when the user chose to keep a layer without a verified conductivity in the wall:
        /// its thickness still counts, its thermal resistance is taken as 0 (conservative U-value).
        /// No conductivity is invented. Omitted from the JSON when false.
        /// </summary>
        [JsonPropertyName("thermal_resistance_excluded")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ThermalResistanceExcluded { get; set; }
    }

    public sealed class OptimisationSettings
    {
        [JsonPropertyName("objectives")]
        public List<string> Objectives { get; set; } = new()
        {
            "minimise_u_value",
            "minimise_carbon",
            "minimise_cost"
        };

        /// <summary>Normalised user priorities (sum 1). Used by Stage 9.10 to rank the Pareto set.</summary>
        [JsonPropertyName("priority_weights")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, double>? PriorityWeights { get; set; }

        [JsonPropertyName("constraints")]
        public OptimisationConstraints Constraints { get; set; } = new();

        [JsonPropertyName("algorithm")]
        public AlgorithmSettings Algorithm { get; set; } = new();
    }

    public sealed class OptimisationConstraints
    {
        [JsonPropertyName("maximum_wall_thickness_mm")]
        public double MaximumWallThicknessMm { get; set; } = 350;

        [JsonPropertyName("minimum_insulation_thickness_mm")]
        public double MinimumInsulationThicknessMm { get; set; } = 40;

        [JsonPropertyName("maximum_insulation_thickness_mm")]
        public double MaximumInsulationThicknessMm { get; set; } = 200;

        [JsonPropertyName("thickness_step_mm")]
        public double ThicknessStepMm { get; set; } = 10;
    }

    public sealed class AlgorithmSettings
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "NSGA-II";

        [JsonPropertyName("population_size")]
        public int PopulationSize { get; set; } = 40;

        [JsonPropertyName("generations")]
        public int Generations { get; set; } = 60;

        [JsonPropertyName("random_seed")]
        public int RandomSeed { get; set; } = 42;
    }

    public sealed class ExecutionSettings
    {
        [JsonPropertyName("mode")]
        public string Mode { get; set; } = OptimisationEngineModes.Stage910;

        [JsonPropertyName("timeout_seconds")]
        public int TimeoutSeconds { get; set; } = 600;
    }
}
