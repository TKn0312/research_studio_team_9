using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    public sealed class AiAssemblyMatch
    {
        public string AssemblyId { get; set; } = "";
        public string AssemblyName { get; set; } = "";
        public string AssemblyClass { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public double? TotalThicknessMm { get; set; }
        public double? UValue { get; set; }
        public double? SoundTldDb { get; set; }
        public string FireResistance { get; set; } = "";
        public string DataStatus { get; set; } = "";
        public double? Similarity { get; set; }
        public int? ClusterId { get; set; }
        public string ClusterLabel { get; set; } = "";
    }

    public sealed class AiQueryResponse
    {
        public string Route { get; set; } = "";
        public string DetectedCategory { get; set; } = "";
        public string Answer { get; set; } = "";
        public int Count { get; set; }
        public List<AiAssemblyMatch> Assemblies { get; set; } = new();
    }

    public sealed class AiPdfExtractionResponse
    {
        public string StagedId { get; set; } = "";
        public string ProductName { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public string ModelNumber { get; set; } = "";
        public string Category { get; set; } = "";
        public string ProductType { get; set; } = "";
        public string VerificationStatus { get; set; } = "";
        public string AttributesJson { get; set; } = "";
    }

    public static class AiBackendClient
    {
        private static readonly HttpClient Http = new HttpClient
        {
            BaseAddress = new Uri("http://127.0.0.1:8000"),
            Timeout = TimeSpan.FromSeconds(60)
        };

        public static async Task<(bool Ok, string Message)> CheckHealthAsync()
        {
            try
            {
                using var res = await Http.GetAsync("/health");
                if (!res.IsSuccessStatusCode)
                    return (false, $"HTTP {(int)res.StatusCode}");

                var body = await res.Content.ReadAsStringAsync();
                var root = JsonNode.Parse(body)?.AsObject();
                var stats = root?["v3_stats"]?.AsObject();
                int assemblies = stats?["assemblies"]?.GetValue<int>() ?? 0;
                int products = stats?["products"]?.GetValue<int>() ?? 0;
                return (true, $"Connected ({assemblies} assemblies · {products} products)");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        private static string? FindBackendDirectory()
        {
            string? envDir = Environment.GetEnvironmentVariable("SPECSYNTH_BACKEND_DIR");
            if (!string.IsNullOrWhiteSpace(envDir) && File.Exists(Path.Combine(envDir, "api.py")))
                return envDir;

            // Walk up from executing assembly location to find SpecSynthAI_Backend/api.py
            string? dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            for (int i = 0; i < 6 && !string.IsNullOrWhiteSpace(dir); i++)
            {
                string candidate = Path.Combine(dir, "SpecSynthAI_Backend");
                if (File.Exists(Path.Combine(candidate, "api.py")))
                    return candidate;
                dir = Directory.GetParent(dir)?.FullName;
            }
            return null;
        }

        private static string? FindPythonExecutable(string backendDir)
        {
            string? envPy = Environment.GetEnvironmentVariable("SPECSYNTH_PYTHON_EXE");
            if (!string.IsNullOrWhiteSpace(envPy) && File.Exists(envPy))
                return envPy;

            string localVenv = Path.Combine(backendDir, ".venv", "Scripts", "python.exe");
            if (File.Exists(localVenv))
                return localVenv;

            string? condaPrefix = Environment.GetEnvironmentVariable("CONDA_PREFIX");
            if (!string.IsNullOrWhiteSpace(condaPrefix))
            {
                string condaPy = Path.Combine(condaPrefix, "python.exe");
                if (File.Exists(condaPy))
                    return condaPy;
            }

            // Check sibling specsynth_261024\.venv if present
            string? repoParent = Directory.GetParent(backendDir)?.Parent?.FullName;
            if (!string.IsNullOrWhiteSpace(repoParent))
            {
                string siblingVenv = Path.Combine(repoParent, "specsynth_261024", ".venv", "Scripts", "python.exe");
                if (File.Exists(siblingVenv))
                    return siblingVenv;
            }

            return "python";
        }

        public static bool TryLaunchLocalBackend(out string info)
        {
            try
            {
                string? backendDir = FindBackendDirectory();
                if (backendDir == null)
                {
                    info = "Could not locate SpecSynthAI_Backend/api.py. Set SPECSYNTH_BACKEND_DIR or start api.py manually.";
                    return false;
                }

                string apiScript = Path.Combine(backendDir, "api.py");
                string? pythonExe = FindPythonExecutable(backendDir);
                if (string.IsNullOrWhiteSpace(pythonExe))
                {
                    info = "Could not locate Python interpreter. Set SPECSYNTH_PYTHON_EXE.";
                    return false;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = $"\"{apiScript}\"",
                    WorkingDirectory = backendDir,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                var proc = Process.Start(psi);
                if (proc == null)
                {
                    info = "Failed to start Python backend process.";
                    return false;
                }

                info = $"Started AI backend using {Path.GetFileName(pythonExe)}.";
                return true;
            }
            catch (Exception ex)
            {
                info = $"Backend launch failed: {ex.Message}";
                return false;
            }
        }

        public static async Task<AiQueryResponse> QueryAsync(string query, string? apiKey = null, int topK = 12)
        {
            var payload = new JsonObject
            {
                ["query"] = query,
                ["api_key"] = apiKey ?? "",
                ["top_k"] = topK
            };

            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using var res = await Http.PostAsync("/api/query", content);
            var json = await res.Content.ReadAsStringAsync();

            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException($"Backend error ({(int)res.StatusCode}): {json}");

            var root = JsonNode.Parse(json)?.AsObject()
                ?? throw new InvalidOperationException("Invalid JSON response from AI backend.");

            var result = new AiQueryResponse
            {
                Route = root["route"]?.GetValue<string>() ?? "hybrid",
                DetectedCategory = root["detected_category"]?.GetValue<string>() ?? "",
                Answer = root["answer"]?.GetValue<string>() ?? "",
                Count = root["count"]?.GetValue<int>() ?? 0
            };

            if (root["assemblies"] is JsonArray arr)
            {
                foreach (var node in arr)
                {
                    if (node is not JsonObject obj) continue;
                    result.Assemblies.Add(new AiAssemblyMatch
                    {
                        AssemblyId = obj["assembly_id"]?.GetValue<string>() ?? "",
                        AssemblyName = obj["assembly_name"]?.GetValue<string>() ?? "",
                        AssemblyClass = obj["assembly_class"]?.GetValue<string>() ?? "",
                        Manufacturer = obj["manufacturer_name"]?.GetValue<string>() ?? "Computed Template",
                        TotalThicknessMm = obj["total_thickness_mm"]?.GetValue<double?>(),
                        UValue = obj["u_value_W_m2K"]?.GetValue<double?>(),
                        SoundTldDb = obj["sound_tld_dB"]?.GetValue<double?>(),
                        FireResistance = obj["fire_resistance"]?.GetValue<string>() ?? "",
                        DataStatus = obj["data_status"]?.GetValue<string>() ?? "",
                        Similarity = obj["similarity"]?.GetValue<double?>(),
                        ClusterId = obj["cluster_id"]?.GetValue<int?>(),
                        ClusterLabel = obj["cluster_label"]?.GetValue<string>() ?? ""
                    });
                }
            }

            return result;
        }

        public static async Task<string> GetAssemblyDetailSummaryAsync(string assemblyId)
        {
            using var res = await Http.GetAsync($"/api/assemblies/{Uri.EscapeDataString(assemblyId)}");
            var json = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException($"Error ({(int)res.StatusCode}): {json}");

            var root = JsonNode.Parse(json)?.AsObject();
            if (root == null) return "No details found.";

            var sb = new StringBuilder();
            sb.AppendLine($"Assembly: {root["assembly_name"]?.GetValue<string>()} ({assemblyId})");
            sb.AppendLine($"Status: {root["data_status"]?.GetValue<string>() ?? "N/A"} | Total: {root["total_thickness_mm"]?.GetValue<double?>()?.ToString("0.#") ?? "N/A"} mm");
            string? src = root["document_title"]?.GetValue<string>() ?? root["source_name"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(src))
                sb.AppendLine($"Source: {src}");
            sb.AppendLine();
            sb.AppendLine("Layers:");
            if (root["layers"] is JsonArray layers && layers.Count > 0)
            {
                foreach (var node in layers)
                {
                    if (node is not JsonObject lyr) continue;
                    var idx = lyr["layer_index"]?.GetValue<int?>() ?? 0;
                    var desc = lyr["material_description"]?.GetValue<string>() ?? "Material Layer";
                    var thk = lyr["thickness_mm"]?.GetValue<double?>();
                    var lam = lyr["lambda_W_mK"]?.GetValue<double?>();
                    var basis = lyr["value_basis"]?.GetValue<string>() ?? "";
                    string lamStr = lam.HasValue ? $" | λ={lam:0.###}" : "";
                    string basisStr = !string.IsNullOrWhiteSpace(basis) ? $" [{basis}]" : "";
                    sb.AppendLine($"  {idx}. {desc} — {thk?.ToString("0.#") ?? "?"} mm{lamStr}{basisStr}");
                }
            }
            else
            {
                sb.AppendLine("  (No layer rows recorded)");
            }
            return sb.ToString().TrimEnd();
        }

        public static async Task<AiPdfExtractionResponse> IngestPdfAsync(string filePath, string apiKey)
        {
            byte[] pdfBytes = await File.ReadAllBytesAsync(filePath);
            string b64 = Convert.ToBase64String(pdfBytes);

            var payload = new JsonObject
            {
                ["filename"] = Path.GetFileName(filePath),
                ["pdf_base64"] = b64,
                ["api_key"] = apiKey,
                ["extract_images"] = false
            };

            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using var res = await Http.PostAsync("/api/ingest-pdf", content);
            var json = await res.Content.ReadAsStringAsync();

            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException($"PDF ingestion error ({(int)res.StatusCode}): {json}");

            var root = JsonNode.Parse(json)?.AsObject();
            var ext = root?["extracted"]?.AsObject();
            var attrs = ext?["attributes"]?.AsObject();

            return new AiPdfExtractionResponse
            {
                StagedId = ext?["staged_id"]?.GetValue<string>() ?? "",
                ProductName = ext?["product_name"]?.GetValue<string>() ?? Path.GetFileName(filePath),
                Manufacturer = ext?["manufacturer"]?.GetValue<string>() ?? "Unknown",
                ModelNumber = ext?["model_number"]?.GetValue<string>() ?? "N/A",
                Category = ext?["category"]?.GetValue<string>() ?? "Needs Review",
                ProductType = ext?["product_type"]?.GetValue<string>() ?? "",
                VerificationStatus = ext?["verification_status"]?.GetValue<string>() ?? "NEEDS_REVIEW",
                AttributesJson = attrs?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "{}"
            };
        }
    }
}
