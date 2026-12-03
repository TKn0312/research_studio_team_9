using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;

namespace SpecSynthAI.AssemblyOptimisation.Services.MultiObjective.Integration
{
    public sealed class OptimisationJsonService
    {
        /// <summary>Result schemas written by the team's engines (Stage 7.2 / catalogue: 1.0.0, Stage 9.10: 1.1.0).</summary>
        private static readonly HashSet<string> SupportedResultSchemas = new(StringComparer.Ordinal) { "1.0.0", "1.1.0" };

        private static readonly JsonSerializerOptions Options = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never
        };

        public string SerializeRequest(OptimisationRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            ValidateRequest(request, forExecution: true);
            return JsonSerializer.Serialize(request, Options);
        }

        /// <summary>Reads a saved request (history). Accepts the legacy Stage 7.2 mode.</summary>
        public OptimisationRequest DeserializeRequest(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Request JSON is empty.", nameof(json));
            var value = JsonSerializer.Deserialize<OptimisationRequest>(json, Options)
                        ?? throw new InvalidDataException("Could not deserialize optimisation request.");
            ValidateRequest(value, forExecution: false);
            return value;
        }

        public OptimisationResult DeserializeResult(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Result JSON is empty.", nameof(json));
            var value = JsonSerializer.Deserialize<OptimisationResult>(json, Options)
                        ?? throw new InvalidDataException("Could not deserialize optimisation result.");
            if (!SupportedResultSchemas.Contains(value.SchemaVersion ?? string.Empty))
                throw new InvalidDataException($"Unsupported result schema: {value.SchemaVersion}");
            value.Summary ??= new OptimisationSummary();
            value.Solutions ??= new List<OptimisationSolution>();
            value.ParetoSolutions ??= new List<CatalogueParetoSolution>();
            value.ExclusionSample ??= new List<CatalogueExclusion>();
            value.Provenance ??= new OptimisationProvenance();
            return value;
        }

        public void WriteRequest(string path, OptimisationRequest request)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, SerializeRequest(request));
        }

        public OptimisationResult ReadResult(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Optimisation result not found.", path);
            return DeserializeResult(File.ReadAllText(path));
        }

        private static void ValidateRequest(OptimisationRequest request, bool forExecution)
        {
            if (request.SchemaVersion != "1.0.0") throw new InvalidDataException("Unsupported request schema version.");
            if (string.IsNullOrWhiteSpace(request.RequestId)) throw new InvalidDataException("request_id is required.");
            if (request.Project == null || string.IsNullOrWhiteSpace(request.Project.ProjectName))
                throw new InvalidDataException("project.project_name is required.");
            if (request.Optimisation?.Constraints == null || request.Optimisation.Algorithm == null)
                throw new InvalidDataException("Optimisation constraints and algorithm are required.");
            var c = request.Optimisation.Constraints;
            if (c.MinimumInsulationThicknessMm <= 0 || c.MaximumInsulationThicknessMm < c.MinimumInsulationThicknessMm ||
                c.ThicknessStepMm <= 0 || c.MaximumWallThicknessMm <= 0)
                throw new InvalidDataException("Invalid thickness constraints.");
            if (request.Optimisation.Algorithm.PopulationSize < 2 || request.Optimisation.Algorithm.Generations < 1)
                throw new InvalidDataException("Invalid NSGA-II population or generation count.");
            if (request.Execution == null) throw new InvalidDataException("execution is required.");

            string mode = request.Execution.Mode;
            if (forExecution ? !OptimisationEngineModes.IsRunnable(mode) : !OptimisationEngineModes.IsKnown(mode))
                throw new InvalidDataException($"Unsupported execution mode '{mode}'.");
            if (request.Execution.TimeoutSeconds < 1) throw new InvalidDataException("Timeout must be positive.");

            if (forExecution)
            {
                var baseline = request.BaselineAssembly
                    ?? throw new InvalidDataException("Select a wall first: the optimisation needs the wall's layers as its baseline.");
                if (baseline.Layers == null || baseline.Layers.Count == 0)
                    throw new InvalidDataException("The selected wall has no layers.");
                if (baseline.ReplaceableLayerOrder is not int order || !baseline.Layers.Exists(l => l.LayerOrder == order))
                    throw new InvalidDataException("Choose which wall layer the optimiser may replace.");
            }
        }
    }
}
