using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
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
        public string Answer { get; set; } = "";
        public int Count { get; set; }
        public List<AiAssemblyMatch> Assemblies { get; set; } = new();
    }

    public sealed class AiPdfExtractionResponse
    {
        public string AssemblyId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public double? ThicknessMm { get; set; }
        public string FireResistance { get; set; } = "";
        public string RawSummary { get; set; } = "";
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
                int chunks = stats?["chroma_chunks"]?.GetValue<int>() ?? 0;
                return (true, $"Connected ({assemblies} v3.0 assemblies · {chunks} vectors)");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static bool TryLaunchLocalBackend(out string info)
        {
            try
            {
                string[] candidatePythons =
                {
                    @"C:\Users\soumy\specsynth_261024\.venv\Scripts\python.exe",
                    "python"
                };

                string? pythonExe = null;
                foreach (var p in candidatePythons)
                {
                    if (p == "python" || File.Exists(p))
                    {
                        pythonExe = p;
                        break;
                    }
                }

                string[] candidateScripts =
                {
                    @"C:\Users\soumy\research_studio_team_9\SpecSynthAI_Backend\api.py",
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SpecSynthAI_Backend", "api.py")
                };

                string? apiScript = null;
                foreach (var s in candidateScripts)
                {
                    if (File.Exists(s))
                    {
                        apiScript = s;
                        break;
                    }
                }

                if (pythonExe == null || apiScript == null)
                {
                    info = "Could not locate SpecSynthAI_Backend/api.py or Python executable.";
                    return false;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = $"\"{apiScript}\"",
                    WorkingDirectory = Path.GetDirectoryName(apiScript)!,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                info = "Started SpecSynth AI Python backend in background.";
                return true;
            }
            catch (Exception ex)
            {
                info = ex.Message;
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
                        Manufacturer = obj["manufacturer_name"]?.GetValue<string>() ?? "Generic / Computed",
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
            sb.AppendLine($"Total Thickness: {root["total_thickness_mm"]?.GetValue<double?>()?.ToString("0.#") ?? "N/A"} mm");
            sb.AppendLine();
            sb.AppendLine("Layers:");
            if (root["layers"] is JsonArray layers && layers.Count > 0)
            {
                foreach (var node in layers)
                {
                    if (node is not JsonObject lyr) continue;
                    var idx = lyr["layer_index"]?.GetValue<int?>() ?? 0;
                    var role = lyr["layer_role"]?.GetValue<string>() ?? "layer";
                    var desc = lyr["material_description"]?.GetValue<string>() ?? "";
                    var thk = lyr["thickness_mm"]?.GetValue<double?>();
                    var lam = lyr["lambda_W_mK"]?.GetValue<double?>();
                    string lamStr = lam.HasValue ? $" (λ={lam:0.###})" : "";
                    sb.AppendLine($"  {idx}. [{role}] {desc} — {thk?.ToString("0.#") ?? "?"} mm{lamStr}");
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
            var extracted = root?["extracted"]?.AsObject();
            var row = extracted?["row"]?.AsObject();

            return new AiPdfExtractionResponse
            {
                AssemblyId = extracted?["assembly_id"]?.GetValue<string>() ?? "",
                Name = row?["name_en"]?.GetValue<string>() ?? Path.GetFileName(filePath),
                Manufacturer = row?["manufacturer"]?.GetValue<string>() ?? "",
                ThicknessMm = row?["total_thickness_mm"]?.GetValue<double?>(),
                FireResistance = row?["fire_resistance"]?.GetValue<string>() ?? "",
                RawSummary = row?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? json
            };
        }
    }
}
