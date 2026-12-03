using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;

namespace SpecSynthAI.AssemblyOptimisation.Services.MultiObjective.Integration
{
    /// <summary>
    /// Reads saved request/result pairs from every configured run folder (Stage 9.10 and catalogue).
    /// Read-only: nothing is executed or rewritten. Anything that cannot be paired or read is
    /// reported as a data-integrity warning instead of being shown as a run.
    /// </summary>
    public sealed class OptimisationRunHistoryService
    {
        private static readonly string[] TimestampFormats =
        {
            "yyyyMMdd-HHmmss-fff",
            "yyyyMMdd-HHmmss"
        };

        private readonly IReadOnlyList<string> _outputDirectories;
        private readonly OptimisationJsonService _jsonService = new();
        private readonly List<string> _lastScanWarnings = new();

        public OptimisationRunHistoryService()
            : this(SpecSynthAI.Services.OptimisationEngineLocations.HistoryDirectories())
        {
        }

        public OptimisationRunHistoryService(string outputDirectory)
            : this(new[] { outputDirectory })
        {
        }

        public OptimisationRunHistoryService(IEnumerable<string> outputDirectories)
        {
            _outputDirectories = (outputDirectories ?? Array.Empty<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public IReadOnlyList<string> LastScanWarnings => _lastScanWarnings;

        public IReadOnlyList<string> OutputDirectories => _outputDirectories;

        public string LastScanSummary { get; private set; } = "History has not been scanned yet.";

        public string LastScanHeadline { get; private set; } = string.Empty;

        public List<OptimisationRunHistoryItem> GetHistory()
        {
            _lastScanWarnings.Clear();
            var history = new List<OptimisationRunHistoryItem>();

            if (_outputDirectories.Count == 0)
            {
                LastScanHeadline = "No run folders configured.";
                LastScanSummary = "Set ResearchProjectRoot in specsynth_settings.json to see saved optimisation runs.";
                return history;
            }

            int requestFileCount = 0, resultFileCount = 0, missingPairCount = 0, invalidCount = 0, duplicateCount = 0, orphanCount = 0;
            var seenIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (string directory in _outputDirectories)
            {
                if (!Directory.Exists(directory))
                {
                    _lastScanWarnings.Add($"Run folder does not exist: {directory}");
                    continue;
                }

                string[] requestFiles = Directory.GetFiles(directory, "request_*.json", SearchOption.TopDirectoryOnly);
                string[] resultFiles = Directory.GetFiles(directory, "result_*.json", SearchOption.TopDirectoryOnly);
                requestFileCount += requestFiles.Length;
                resultFileCount += resultFiles.Length;

                foreach (string requestPath in requestFiles)
                {
                    string fileName = Path.GetFileName(requestPath);
                    try
                    {
                        OptimisationRequest request = _jsonService.DeserializeRequest(File.ReadAllText(requestPath));
                        string requestId = request.RequestId?.Trim() ?? string.Empty;

                        if (string.IsNullOrWhiteSpace(requestId))
                        {
                            invalidCount++;
                            _lastScanWarnings.Add($"{fileName}: request ID is empty.");
                            continue;
                        }

                        if (!string.Equals(fileName, $"request_{requestId}.json", StringComparison.OrdinalIgnoreCase))
                        {
                            invalidCount++;
                            _lastScanWarnings.Add($"{fileName}: file name does not match request ID '{requestId}'.");
                            continue;
                        }

                        string resultPath = Path.Combine(directory, $"result_{requestId}.json");
                        if (!File.Exists(resultPath))
                        {
                            missingPairCount++;
                            _lastScanWarnings.Add($"{requestId}: result file is missing.");
                            continue;
                        }

                        OptimisationResult result = _jsonService.ReadResult(resultPath);
                        if (!string.Equals(requestId, result.RequestId, StringComparison.Ordinal))
                        {
                            invalidCount++;
                            _lastScanWarnings.Add($"{requestId}: request and result IDs do not match.");
                            continue;
                        }

                        if (!seenIds.Add(requestId))
                        {
                            duplicateCount++;
                            _lastScanWarnings.Add($"{requestId}: duplicate run ID in another folder; only the first is listed.");
                            continue;
                        }

                        string mode = !string.IsNullOrWhiteSpace(result.Mode) ? result.Mode : request.Execution?.Mode ?? string.Empty;

                        history.Add(new OptimisationRunHistoryItem
                        {
                            RequestId = requestId,
                            RunDateTime = ParseRunTime(requestId, requestPath),
                            Status = string.IsNullOrWhiteSpace(result.Status) ? "Unknown" : result.Status,
                            EngineMode = mode,
                            CandidateCount = result.Summary.CandidateCount,
                            EvaluatedCount = result.IsCatalogue ? result.Summary.EvaluatedVariantCount : null,
                            ParetoSolutionCount = result.ParetoCount,
                            MatchesExhaustiveReference = result.Summary.MatchesExhaustiveReference,
                            Objectives = request.Optimisation?.Objectives?.ToList() ?? new List<string>(),
                            AssemblyName = request.BaselineAssembly?.AssemblyName ?? string.Empty,
                            RequestFilePath = requestPath,
                            ResultFilePath = resultPath
                        });
                    }
                    catch (Exception ex)
                    {
                        invalidCount++;
                        _lastScanWarnings.Add($"{fileName}: {ex.Message}");
                    }
                }

                foreach (string resultPath in resultFiles)
                {
                    string resultFileName = Path.GetFileName(resultPath);
                    string requestId = Path.GetFileNameWithoutExtension(resultFileName).Substring("result_".Length);
                    if (!File.Exists(Path.Combine(directory, $"request_{requestId}.json")))
                    {
                        orphanCount++;
                        _lastScanWarnings.Add($"{resultFileName}: matching request file is missing.");
                    }
                }
            }

            var ordered = history
                .OrderByDescending(item => item.RunDateTime)
                .ThenByDescending(item => item.RequestId, StringComparer.Ordinal)
                .ToList();

            int catalogueCount = ordered.Count(x => x.EngineMode == OptimisationEngineModes.Catalogue);
            int stage910Count = ordered.Count(x => x.EngineMode == OptimisationEngineModes.Stage910);
            int legacyCount = ordered.Count - catalogueCount - stage910Count;

            LastScanHeadline =
                $"{ordered.Count} complete runs · {catalogueCount} catalogue · {stage910Count} Stage 9.10" +
                (legacyCount > 0 ? $" · {legacyCount} Stage 7.2 (legacy)" : string.Empty) +
                $" · {_lastScanWarnings.Count} data-integrity warnings";

            LastScanSummary =
                $"{ordered.Count} valid run(s) found across {_outputDirectories.Count} configured folder(s). " +
                $"{requestFileCount} request file(s), {resultFileCount} result file(s), " +
                $"{missingPairCount} missing pair(s), {duplicateCount} duplicate group(s), " +
                $"{orphanCount} orphan result(s), {invalidCount} invalid file/pair(s).";

            return ordered;
        }

        public OptimisationResult LoadResult(OptimisationRunHistoryItem historyItem)
        {
            if (historyItem == null)
                throw new ArgumentNullException(nameof(historyItem));

            if (string.IsNullOrWhiteSpace(historyItem.ResultFilePath))
                throw new InvalidDataException("Result file path is missing.");

            string fullResultPath = Path.GetFullPath(historyItem.ResultFilePath);
            bool insideConfiguredFolder = _outputDirectories.Any(directory =>
                fullResultPath.StartsWith(
                    Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase));

            if (!insideConfiguredFolder)
                throw new InvalidDataException("Selected result file is outside the configured run folders.");

            OptimisationResult result = _jsonService.ReadResult(fullResultPath);

            if (!string.Equals(result.RequestId, historyItem.RequestId, StringComparison.Ordinal))
                throw new InvalidDataException("Selected history record does not match its result file.");

            return result;
        }

        private static DateTime ParseRunTime(string requestId, string requestPath)
        {
            foreach (string prefix in new[] { "SSAI-OPT-", "SSAI-CAT-" })
            {
                if (!requestId.StartsWith(prefix, StringComparison.Ordinal))
                    continue;

                if (DateTime.TryParseExact(requestId.Substring(prefix.Length), TimestampFormats,
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
                    return parsed;
            }

            return File.GetLastWriteTime(requestPath);
        }
    }
}
