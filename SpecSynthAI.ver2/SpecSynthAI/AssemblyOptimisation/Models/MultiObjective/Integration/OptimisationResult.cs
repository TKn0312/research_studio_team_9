using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration
{
    /// <summary>
    /// Result written by either Python engine. Stage 9.10 / 7.2 fill <see cref="Solutions"/>;
    /// the catalogue engine fills <see cref="ParetoSolutions"/>, <see cref="Catalogue"/> and <see cref="Assembly"/>.
    /// </summary>
    public sealed class OptimisationResult
    {
        [JsonPropertyName("schema_version")]
        public string SchemaVersion { get; set; } = "1.0.0";

        [JsonPropertyName("request_id")]
        public string RequestId { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string Status { get; set; } = "failed";

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        /// <summary>Top-level mode (catalogue engine). Stage engines report it in provenance.</summary>
        [JsonPropertyName("execution_mode")]
        public string? ExecutionMode { get; set; }

        [JsonPropertyName("summary")]
        public OptimisationSummary Summary { get; set; } = new();

        [JsonPropertyName("solutions")]
        public List<OptimisationSolution> Solutions { get; set; } = new();

        [JsonPropertyName("pareto_solutions")]
        public List<CatalogueParetoSolution> ParetoSolutions { get; set; } = new();

        [JsonPropertyName("catalogue")]
        public CatalogueInfo? Catalogue { get; set; }

        [JsonPropertyName("assembly")]
        public CatalogueAssemblyInfo? Assembly { get; set; }

        [JsonPropertyName("exclusion_sample")]
        public List<CatalogueExclusion> ExclusionSample { get; set; } = new();

        [JsonPropertyName("provenance")]
        public OptimisationProvenance Provenance { get; set; } = new();

        [JsonIgnore]
        public string Mode =>
            !string.IsNullOrWhiteSpace(ExecutionMode) ? ExecutionMode! :
            Provenance?.ExecutionMode ?? string.Empty;

        [JsonIgnore]
        public bool IsCatalogue => Mode == OptimisationEngineModes.Catalogue;

        [JsonIgnore]
        public int ParetoCount => IsCatalogue ? ParetoSolutions.Count : Solutions.Count;
    }

    public sealed class OptimisationSummary
    {
        [JsonPropertyName("candidate_count")]
        public int CandidateCount { get; set; }

        [JsonPropertyName("pareto_solution_count")]
        public int ParetoSolutionCount { get; set; }

        [JsonPropertyName("exhaustive_reference_pareto_count")]
        public int ExhaustiveReferenceParetoCount { get; set; }

        [JsonPropertyName("matches_exhaustive_reference")]
        public bool MatchesExhaustiveReference { get; set; }

        [JsonPropertyName("priority_ranked")]
        public bool PriorityRanked { get; set; }

        [JsonPropertyName("thermal_evaluator")]
        public string? ThermalEvaluator { get; set; }

        [JsonPropertyName("replaceable_layer_order")]
        public int? ReplaceableLayerOrder { get; set; }

        // Catalogue engine
        [JsonPropertyName("evaluated_variant_count")]
        public int? EvaluatedVariantCount { get; set; }

        [JsonPropertyName("excluded_by_assembly_constraints")]
        public int? ExcludedByAssemblyConstraints { get; set; }

        [JsonPropertyName("baseline_u_value_w_m2k")]
        public double? BaselineUValueWm2K { get; set; }

        [JsonPropertyName("baseline_improving_variant_count")]
        public int? BaselineImprovingVariantCount { get; set; }

        [JsonPropertyName("selected_objectives")]
        public List<string>? SelectedObjectives { get; set; }

        [JsonPropertyName("pareto_method")]
        public string? ParetoMethod { get; set; }
    }

    public sealed class OptimisationSolution
    {
        [JsonPropertyName("material_id")]
        public string MaterialId { get; set; } = string.Empty;

        [JsonPropertyName("material_label")]
        public string MaterialLabel { get; set; } = string.Empty;

        [JsonPropertyName("thickness_mm")]
        public double ThicknessMm { get; set; }

        [JsonPropertyName("u_value_W_m2K")]
        public double UValueWm2K { get; set; }

        [JsonPropertyName("carbon_kgCO2e_m2")]
        public double? CarbonKgCo2eM2 { get; set; }

        [JsonPropertyName("cost_eur_m2")]
        public double? CostEurM2 { get; set; }

        [JsonPropertyName("wall_thickness_mm")]
        public double WallThicknessMm { get; set; }

        [JsonPropertyName("feasible")]
        public bool Feasible { get; set; }

        [JsonPropertyName("model_out_of_domain")]
        public bool ModelOutOfDomain { get; set; }

        [JsonPropertyName("out_of_domain_features")]
        public string? OutOfDomainFeatures { get; set; }

        [JsonPropertyName("substrate_resistance_m2k_w")]
        public double? SubstrateResistanceM2KW { get; set; }

        [JsonPropertyName("insulation_lambda_w_mk")]
        public double? InsulationLambdaWmK { get; set; }

        [JsonPropertyName("lining_thickness_mm")]
        public double? LiningThicknessMm { get; set; }

        [JsonPropertyName("lining_lambda_w_mk")]
        public double? LiningLambdaWmK { get; set; }

        [JsonPropertyName("carbon_cost_status")]
        public string? CarbonCostStatus { get; set; }

        // Stage 9.10
        [JsonPropertyName("optimised_layer_name")]
        public string? OptimisedLayerName { get; set; }

        [JsonPropertyName("priority_rank")]
        public int? PriorityRank { get; set; }

        [JsonPropertyName("priority_score")]
        public double? PriorityScore { get; set; }

        [JsonPropertyName("pareto_rank")]
        public int? ParetoRank { get; set; }
    }

    // =========================================================
    // CATALOGUE ENGINE
    // =========================================================

    public sealed class CatalogueParetoSolution
    {
        [JsonPropertyName("candidate_id")]
        public string CandidateId { get; set; } = string.Empty;

        [JsonPropertyName("product_id")]
        public string ProductId { get; set; } = string.Empty;

        [JsonPropertyName("variant_id")]
        public string VariantId { get; set; } = string.Empty;

        [JsonPropertyName("variant_name")]
        public string VariantName { get; set; } = string.Empty;

        [JsonPropertyName("thickness_mm")]
        public double ThicknessMm { get; set; }

        [JsonPropertyName("wall_thickness_mm")]
        public double WallThicknessMm { get; set; }

        [JsonPropertyName("thermal_conductivity_w_mk")]
        public double? ThermalConductivityWmK { get; set; }

        [JsonPropertyName("candidate_thermal_resistance_m2k_w")]
        public double? CandidateThermalResistance { get; set; }

        [JsonPropertyName("total_resistance_m2k_w")]
        public double TotalResistance { get; set; }

        [JsonPropertyName("u_value_w_m2k")]
        public double UValueWm2K { get; set; }

        [JsonPropertyName("gwp_a1_a3_kgco2e_per_m2")]
        public double? GwpPerM2 { get; set; }

        [JsonPropertyName("price_per_m2")]
        public double? PricePerM2 { get; set; }

        [JsonPropertyName("price_currency")]
        public string? PriceCurrency { get; set; }

        [JsonPropertyName("baseline_comparison")]
        public CatalogueBaselineComparison? BaselineComparison { get; set; }

        [JsonPropertyName("carbon")]
        public CatalogueEvidence? Carbon { get; set; }

        [JsonPropertyName("cost")]
        public CatalogueCostEvidence? Cost { get; set; }

        [JsonPropertyName("provenance")]
        public CatalogueVariantProvenance? Provenance { get; set; }

        [JsonPropertyName("pareto_rank")]
        public int ParetoRank { get; set; }

        [JsonIgnore]
        public double? ImprovementPercent => BaselineComparison?.UValueImprovementPercent;

        [JsonIgnore]
        public string DataStatus => Provenance?.DataStatus ?? "UNKNOWN";

        [JsonIgnore]
        public string Evidence
        {
            get
            {
                var ids = new List<string>();
                if (Provenance?.SourceIds != null) ids.AddRange(Provenance.SourceIds);
                if (!string.IsNullOrWhiteSpace(Carbon?.EvidenceId) && !ids.Contains(Carbon!.EvidenceId!)) ids.Add(Carbon.EvidenceId!);
                if (!string.IsNullOrWhiteSpace(Cost?.EvidenceId) && !ids.Contains(Cost!.EvidenceId!)) ids.Add(Cost.EvidenceId!);
                return ids.Count == 0 ? "—" : string.Join(", ", ids);
            }
        }
    }

    public sealed class CatalogueBaselineComparison
    {
        [JsonPropertyName("baseline_u_value_w_m2k")]
        public double BaselineUValueWm2K { get; set; }

        [JsonPropertyName("u_value_delta_w_m2k")]
        public double UValueDelta { get; set; }

        [JsonPropertyName("u_value_improvement_percent")]
        public double UValueImprovementPercent { get; set; }

        [JsonPropertyName("improves_baseline_thermal_performance")]
        public bool ImprovesBaseline { get; set; }
    }

    public sealed class CatalogueEvidence
    {
        [JsonPropertyName("gwp_a1_a3_kgco2e_per_m2")]
        public double? GwpPerM2 { get; set; }

        [JsonPropertyName("declared_unit")]
        public string? DeclaredUnit { get; set; }

        [JsonPropertyName("evidence_id")]
        public string? EvidenceId { get; set; }
    }

    public sealed class CatalogueCostEvidence
    {
        [JsonPropertyName("price_per_m2")]
        public double? PricePerM2 { get; set; }

        [JsonPropertyName("currency")]
        public string? Currency { get; set; }

        [JsonPropertyName("price_type")]
        public string? PriceType { get; set; }

        [JsonPropertyName("price_date")]
        public string? PriceDate { get; set; }

        [JsonPropertyName("market")]
        public string? Market { get; set; }

        [JsonPropertyName("evidence_id")]
        public string? EvidenceId { get; set; }
    }

    public sealed class CatalogueVariantProvenance
    {
        [JsonPropertyName("data_status")]
        public string? DataStatus { get; set; }

        [JsonPropertyName("variant_source_status")]
        public string? VariantSourceStatus { get; set; }

        [JsonPropertyName("source_ids")]
        public List<string> SourceIds { get; set; } = new();

        [JsonPropertyName("qa_flags")]
        public List<string> QaFlags { get; set; } = new();
    }

    public sealed class CatalogueInfo
    {
        [JsonPropertyName("dataset_name")]
        public string? DatasetName { get; set; }

        [JsonPropertyName("dataset_version")]
        public string? DatasetVersion { get; set; }

        [JsonPropertyName("candidate_file")]
        public string? CandidateFile { get; set; }

        [JsonPropertyName("eligibility_policy_version")]
        public string? EligibilityPolicyVersion { get; set; }
    }

    public sealed class CatalogueAssemblyInfo
    {
        [JsonPropertyName("assembly_id")]
        public string? AssemblyId { get; set; }

        [JsonPropertyName("assembly_name")]
        public string? AssemblyName { get; set; }

        [JsonPropertyName("replaceable_layer_order")]
        public int? ReplaceableLayerOrder { get; set; }

        [JsonPropertyName("replaced_layer_material_name")]
        public string? ReplacedLayerMaterialName { get; set; }

        [JsonPropertyName("fixed_layer_resistance_m2k_w")]
        public double? FixedLayerResistance { get; set; }

        [JsonPropertyName("fixed_layer_thickness_mm")]
        public double? FixedLayerThicknessMm { get; set; }

        [JsonPropertyName("baseline_u_value_w_m2k")]
        public double? BaselineUValueWm2K { get; set; }
    }

    public sealed class CatalogueExclusion
    {
        [JsonPropertyName("variant_id")]
        public string VariantId { get; set; } = string.Empty;

        [JsonPropertyName("reason")]
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class OptimisationProvenance
    {
        [JsonPropertyName("model")]
        public string? Model { get; set; }

        [JsonPropertyName("optimisation_algorithm")]
        public string? OptimisationAlgorithm { get; set; }

        [JsonPropertyName("training_data_scope")]
        public string? TrainingDataScope { get; set; }

        [JsonPropertyName("thermal_evaluator")]
        public string? ThermalEvaluator { get; set; }

        [JsonPropertyName("candidate_material_catalogue_status")]
        public string? CandidateMaterialCatalogueStatus { get; set; }

        [JsonPropertyName("carbon_cost_data_status")]
        public string? CarbonCostDataStatus { get; set; }

        [JsonPropertyName("execution_mode")]
        public string? ExecutionMode { get; set; }

        [JsonPropertyName("engine_invoked")]
        public bool EngineInvoked { get; set; }

        // Catalogue engine
        [JsonPropertyName("catalogue_data_used")]
        public bool? CatalogueDataUsed { get; set; }

        [JsonPropertyName("synthetic_carbon_or_cost_used")]
        public bool? SyntheticCarbonOrCostUsed { get; set; }

        [JsonPropertyName("stage7_2_report")]
        public JsonElement Stage7_2Report { get; set; }
    }
}
