using System;
using System.Collections.Generic;
using System.Linq;

namespace SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration
{
    public sealed class OptimisationRunHistoryItem
    {
        public string RequestId { get; set; } = string.Empty;

        public DateTime RunDateTime { get; set; }

        public string Status { get; set; } = "Unknown";

        /// <summary>Execution mode (see <see cref="OptimisationEngineModes"/>).</summary>
        public string EngineMode { get; set; } = string.Empty;

        public int CandidateCount { get; set; }

        /// <summary>Catalogue runs: variants evaluated after the thickness constraints.</summary>
        public int? EvaluatedCount { get; set; }

        public int ParetoSolutionCount { get; set; }

        public bool MatchesExhaustiveReference { get; set; }

        public List<string> Objectives { get; set; } = new();

        public string AssemblyName { get; set; } = string.Empty;

        public string RequestFilePath { get; set; } = string.Empty;

        public string ResultFilePath { get; set; } = string.Empty;

        public string EngineLabel => OptimisationEngineModes.Label(EngineMode);

        public bool IsCatalogue => EngineMode == OptimisationEngineModes.Catalogue;

        public string ObjectivesLabel => Objectives.Count == 0
            ? "objectives not recorded"
            : string.Join(" + ", Objectives.Select(o => o switch
            {
                "minimise_u_value" => "U-value",
                "minimise_carbon" => "Carbon",
                "minimise_cost" => "Cost",
                _ => o
            }));

        public string DisplayLabel =>
            $"{RunDateTime:yyyy-MM-dd HH:mm}  |  {EngineLabel}  |  {Status.ToUpperInvariant()}\n" +
            (EvaluatedCount.HasValue
                ? $"{EvaluatedCount} evaluated  |  "
                : $"{CandidateCount} candidates  |  ") +
            $"{ParetoSolutionCount} Pareto  |  {ObjectivesLabel}" +
            (string.IsNullOrWhiteSpace(AssemblyName) ? string.Empty : $"  |  {AssemblyName}") +
            $"\n{RequestId}";

        /// <summary>Combo boxes with a custom template show ToString(), so return the label on one line.</summary>
        public override string ToString() => DisplayLabel.Replace("\n", "  |  ");
    }
}
