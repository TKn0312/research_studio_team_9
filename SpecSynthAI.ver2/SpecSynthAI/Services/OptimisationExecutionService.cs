using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.AssemblyOptimisation.Services.MultiObjective.Integration;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Where each optimisation engine lives under ResearchProjectRoot (specsynth_settings.json),
    /// and where its request/result pairs are written. The same folders are read by the run history.
    /// </summary>
    public static class OptimisationEngineLocations
    {
        private static string ProjectRoot => SpecSynthSettings.Current.ResearchProjectRoot;

        private static string ResearchRoot => Path.Combine(ProjectRoot, "05_Research_Experiments");

        public static string WorkingDirectory(string mode) => mode == OptimisationEngineModes.Catalogue
            ? Path.Combine(ResearchRoot, "05_Catalogue_Optimisation_Integration", "02_Scripts")
            : Path.Combine(ResearchRoot, "04_Integration");

        public static string EntryScript(string mode) => mode == OptimisationEngineModes.Catalogue
            ? Path.Combine(WorkingDirectory(mode), "run_catalogue_discrete_optimisation.py")
            : Path.Combine(WorkingDirectory(mode), "run_optimisation.py");

        public static string OutputDirectory(string mode) => mode == OptimisationEngineModes.Catalogue
            ? Path.Combine(ResearchRoot, "05_Catalogue_Optimisation_Integration", "03_Output", "revit_runs")
            : Path.Combine(ResearchRoot, "04_Integration", "output");

        public static string RequestIdPrefix(string mode) =>
            mode == OptimisationEngineModes.Catalogue ? "SSAI-CAT-" : "SSAI-OPT-";

        /// <summary>Both run folders, Stage 9.10 first.</summary>
        public static IReadOnlyList<string> HistoryDirectories() => string.IsNullOrWhiteSpace(ProjectRoot)
            ? Array.Empty<string>()
            : new[]
            {
                OutputDirectory(OptimisationEngineModes.Stage910),
                OutputDirectory(OptimisationEngineModes.Catalogue)
            };
    }

    public sealed class OptimisationExecutionService
    {
        private static string ProjectRoot => SpecSynthSettings.Current.ResearchProjectRoot;

        private static string PythonExecutable => SpecSynthSettings.Current.PythonExecutable;

        private static readonly HashSet<string> SupportedObjectives =
            new(StringComparer.Ordinal)
            {
                "minimise_u_value",
                "minimise_carbon",
                "minimise_cost"
            };

        private readonly PythonEngineService _pythonEngine = new();
        private readonly OptimisationJsonService _jsonService = new();

        // =====================================================
        // RUN — USER-DEFINED REQUEST FOR THE SELECTED WALL
        // =====================================================

        public async Task<OptimisationResult> RunAsync(
            OptimisationRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            string mode = request.Execution?.Mode ?? string.Empty;
            ValidateEnvironment(mode);

            // A unique ID per run, so earlier runs are never overwritten.
            request.RequestId =
                OptimisationEngineLocations.RequestIdPrefix(mode) +
                DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");

            ValidateUserRequest(request);

            string outputDirectory = OptimisationEngineLocations.OutputDirectory(mode);
            string requestPath = Path.Combine(outputDirectory, $"request_{request.RequestId}.json");
            string resultPath = Path.Combine(outputDirectory, $"result_{request.RequestId}.json");

            _jsonService.WriteRequest(requestPath, request);

            await _pythonEngine.ExecuteAsync(
                PythonExecutable,
                OptimisationEngineLocations.EntryScript(mode),
                requestPath,
                resultPath,
                OptimisationEngineLocations.WorkingDirectory(mode),
                request.Execution!.TimeoutSeconds,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            OptimisationResult result = _jsonService.ReadResult(resultPath);
            ValidateResult(result, request.RequestId);
            return result;
        }

        /// <summary>Writes the request exactly as it would be sent to Python, without running it.</summary>
        public void ExportRequest(OptimisationRequest request, string path)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (string.IsNullOrWhiteSpace(request.RequestId) || !request.RequestId.StartsWith("SSAI-", StringComparison.Ordinal))
            {
                request.RequestId =
                    OptimisationEngineLocations.RequestIdPrefix(request.Execution?.Mode ?? string.Empty) +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            }

            ValidateUserRequest(request);
            _jsonService.WriteRequest(path, request);
        }

        // =====================================================
        // ENVIRONMENT VALIDATION
        // =====================================================

        private static void ValidateEnvironment(string mode)
        {
            if (!OptimisationEngineModes.IsRunnable(mode))
                throw new InvalidOperationException($"Unsupported optimisation engine '{mode}'.");

            if (string.IsNullOrWhiteSpace(PythonExecutable))
                throw new InvalidOperationException(SpecSynthSettings.NotConfiguredMessage("PythonExecutable"));

            if (string.IsNullOrWhiteSpace(ProjectRoot))
                throw new InvalidOperationException(SpecSynthSettings.NotConfiguredMessage("ResearchProjectRoot"));

            if (!File.Exists(PythonExecutable))
                throw new FileNotFoundException("Python executable not found.", PythonExecutable);

            string script = OptimisationEngineLocations.EntryScript(mode);
            if (!File.Exists(script))
                throw new FileNotFoundException($"{OptimisationEngineModes.Label(mode)} engine not found.", script);

            Directory.CreateDirectory(OptimisationEngineLocations.OutputDirectory(mode));
        }

        // =====================================================
        // REQUEST VALIDATION
        // =====================================================

        private void ValidateUserRequest(OptimisationRequest request)
        {
            if (request.Project == null || string.IsNullOrWhiteSpace(request.Project.ProjectName))
                throw new InvalidDataException("Project name is required.");

            if (request.Optimisation?.Constraints == null || request.Optimisation.Algorithm == null)
                throw new InvalidDataException("Optimisation constraints and algorithm settings are required.");

            if (request.Execution == null)
                throw new InvalidDataException("Execution settings are required.");

            var objectives = request.Optimisation.Objectives;
            if (objectives == null || objectives.Count == 0)
                throw new InvalidDataException("Select at least one optimisation objective.");
            if (objectives.Distinct().Count() != objectives.Count)
                throw new InvalidDataException("Duplicate optimisation objectives are not allowed.");
            foreach (string objective in objectives)
            {
                if (!SupportedObjectives.Contains(objective))
                    throw new InvalidDataException($"Unsupported optimisation objective: {objective}");
            }

            var constraints = request.Optimisation.Constraints;
            if (constraints.MinimumInsulationThicknessMm <= 0)
                throw new InvalidDataException("Minimum insulation thickness must be positive.");
            if (constraints.MaximumInsulationThicknessMm < constraints.MinimumInsulationThicknessMm)
                throw new InvalidDataException("Maximum insulation thickness cannot be less than minimum thickness.");
            if (constraints.ThicknessStepMm <= 0)
                throw new InvalidDataException("Thickness increment must be positive.");
            if (constraints.MaximumWallThicknessMm <= 0)
                throw new InvalidDataException("Maximum wall thickness must be positive.");

            var algorithm = request.Optimisation.Algorithm;
            if (algorithm.Name != "NSGA-II")
                throw new InvalidDataException("Only NSGA-II is currently supported.");
            if (algorithm.PopulationSize < 2)
                throw new InvalidDataException("Population size must be at least 2.");
            if (algorithm.Generations < 1)
                throw new InvalidDataException("Generations must be at least 1.");
            if (request.Execution.TimeoutSeconds < 1)
                throw new InvalidDataException("Execution timeout must be positive.");

            string mode = request.Execution.Mode;
            var baseline = request.BaselineAssembly
                ?? throw new InvalidDataException(
                    "No wall baseline. Open the WALL tab, click 'Inspect Wall in Revit' and select a wall first.");

            if (baseline.ReplaceableLayerOrder is not int order)
                throw new InvalidDataException("Choose the wall layer the optimiser may replace.");

            if (baseline.Layers.All(l => l.LayerOrder != order))
                throw new InvalidDataException("The replaceable layer is not one of the wall's layers.");

            foreach (var layer in baseline.Layers.Where(l => l.LayerOrder != order || mode == OptimisationEngineModes.Stage910))
            {
                // Stage 9.10 rebuilds the full baseline U-value; the catalogue engine needs the fixed layers.
                if (layer.ThicknessMm <= 0)
                    throw new InvalidDataException(
                        $"Layer {layer.LayerOrder} '{layer.MaterialName}' has no thickness. 0 mm layers are left out of the request.");

                // A user-excluded layer keeps its thickness and adds no resistance (conservative); nothing is invented.
                if (layer.ThermalResistanceExcluded)
                    continue;

                if (layer.ThermalConductivityWmK is not > 0)
                    throw new InvalidDataException(
                        $"Layer {layer.LayerOrder} '{layer.MaterialName}' has no verified thermal conductivity. " +
                        "No value will be fabricated: assign a thermal asset or a verified product to this material in Revit, " +
                        "choose it as the replaceable layer, or tick 'Keep layers without a verified λ' (counted as R = 0).");
            }

            if (mode == OptimisationEngineModes.Stage910 && baseline.UValueWm2K is not > 0)
                throw new InvalidDataException("Stage 9.10 needs the wall's calculated U-value as its baseline.");

            if (mode == OptimisationEngineModes.Catalogue)
            {
                if (!objectives.Contains("minimise_u_value"))
                    throw new InvalidDataException("The catalogue engine always minimises U-value; keep that objective selected.");
                if (objectives.Contains("minimise_carbon") && objectives.Contains("minimise_cost"))
                    throw new InvalidDataException(
                        "The catalogue has no insulation variant with both evidenced carbon and evidenced cost. " +
                        "Select carbon or cost, not both, for the catalogue engine.");
            }

            _jsonService.SerializeRequest(request);
        }

        // =====================================================
        // RESULT VALIDATION
        // =====================================================

        private static void ValidateResult(OptimisationResult result, string expectedRequestId)
        {
            if (result == null)
                throw new InvalidDataException("Python returned an empty result.");

            if (result.RequestId != expectedRequestId)
                throw new InvalidDataException("Result request ID does not match the submitted request.");

            if (result.Status != "success")
                throw new InvalidOperationException("Python optimisation failed: " + result.Message);

            if (result.Summary == null)
                throw new InvalidDataException("Optimisation summary is missing.");

            int count = result.ParetoCount;
            if (count == 0)
                throw new InvalidDataException("Python returned no Pareto solutions.");

            if (count != result.Summary.ParetoSolutionCount)
                throw new InvalidDataException("Pareto solution count does not match the result summary.");
        }
    }
}
