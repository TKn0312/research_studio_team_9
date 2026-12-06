using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    /// <summary>One value found on a manufacturer page, with its verbatim quote (ver2 web product search).</summary>
    public sealed class WebValue
    {
        public string Field { get; init; } = "";
        public string ValueText { get; init; } = "";
        public string Unit { get; init; } = "";
        public string Condition { get; init; } = "";
        public string Quote { get; init; } = "";
        public string QuoteCheck { get; init; } = "";
        public string Notes { get; init; } = "";
        /// <summary>"PARTIALLY_VERIFIED (web)" or "CANNOT VERIFY". Never "verified".</summary>
        public string Status { get; init; } = "";
    }

    /// <summary>One manufacturer page / datasheet found by the web product search.</summary>
    public sealed class WebProductResult
    {
        public string ProductName { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public string Category { get; init; } = "";
        public string Url { get; init; } = "";
        public string Domain { get; init; } = "";
        public string DocumentKind { get; init; } = "";
        public string Status { get; init; } = "";
        public string Accessed { get; init; } = "";
        public List<WebValue> Values { get; } = new();
        /// <summary>The backend's JSON for this result, sent back unchanged by "Send to review".</summary>
        public JsonObject Raw { get; init; } = new();
    }

    public sealed class WebSearchResponse
    {
        public List<WebProductResult> Results { get; } = new();
        public List<string> Skipped { get; } = new();
        public string Model { get; init; } = "";
    }

    /// <summary>GWP-total A1-A3 of one layer, kg CO2e per m² of wall (ver2 /api/carbon/*, carbon_ver2.py).</summary>
    public sealed class CarbonLayer
    {
        public string Label { get; init; } = "";
        public string VariantId { get; init; } = "";
        public double? KgCo2eM2 { get; init; }
        public string Status { get; init; } = "";
        public string Method { get; init; } = "";
        public string EpdReference { get; init; } = "";
        public string SourceUrl { get; init; } = "";
        public string Notes { get; init; } = "";
    }

    /// <summary>Wall carbon: a total only when every layer has an EPD value, otherwise CANNOT VERIFY.</summary>
    public sealed class CarbonResult
    {
        public double? KgCo2eM2 { get; init; }
        public string Status { get; init; } = "CANNOT VERIFY";
        public int CoveredLayers { get; init; }
        public int TotalLayers { get; init; }
        public double? CoveredSum { get; init; }
        public List<CarbonLayer> Layers { get; } = new();
    }

    /// <summary>A catalogue insulation with λ and an EPD declared per m³ (carbon of any thickness = value × thickness).</summary>
    public sealed class EpdInsulation
    {
        public string ProductId { get; init; } = "";
        public string ProductName { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public string Family { get; init; } = "";
        public double LambdaWmK { get; init; }
        public string LambdaEvidence { get; init; } = "";
        public double GwpPerM3 { get; init; }
        public string Status { get; init; } = "";
        public string Notes { get; init; } = "";
        public string EpdReference { get; init; } = "";
        public string EpdValidUntil { get; init; } = "";
        public string SourceUrl { get; init; } = "";
        public string DatasetNote { get; init; } = "";
    }

    /// <summary>One Revit layer with the catalogue variant id stored on its material by the Material Importer (or null).</summary>
    public sealed record WallLayerProduct(int Index, string MaterialName, double ThicknessMm, string? VariantId);

    /// <summary>
    /// Client for the ver2-only backend routes added on 2026-12-05 (AiBackend_ver2\api.py). The team's
    /// AiBackendClient.cs stays an unchanged copy of the GitHub file, so new calls live here.
    /// </summary>
    public static class Ver2BackendClient
    {
        // The web search fetches several pages and calls Gemini for each: allow up to 4 minutes.
        private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://127.0.0.1:8000"), Timeout = TimeSpan.FromMinutes(4) };

        /// <summary>Gemini key typed in this Revit session (memory only, never saved).</summary>
        public static string SessionGeminiKey { get; set; } = "";

        private static async Task<JsonObject> PostAsync(string path, JsonObject payload)
        {
            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            HttpResponseMessage res;
            try { res = await Http.PostAsync(path, content); }
            catch (HttpRequestException) { throw new InvalidOperationException("The AI backend is not running. Start it in the Ask step."); }
            catch (TaskCanceledException) { throw new InvalidOperationException("The backend took too long to answer."); }
            using (res)
            {
                string json = await res.Content.ReadAsStringAsync();
                JsonObject? root = null;
                try { root = JsonNode.Parse(json)?.AsObject(); } catch { }
                if ((int)res.StatusCode == 404)
                    throw new InvalidOperationException("This backend has no " + path + " route yet. Re-run install.ps1 and restart the backend.");
                if (!res.IsSuccessStatusCode)
                    throw new InvalidOperationException(root?["error"]?.ToString() ?? $"Backend error {(int)res.StatusCode}");
                return root ?? throw new InvalidOperationException("The backend sent no JSON.");
            }
        }

        public static async Task<WebSearchResponse> WebProductSearchAsync(string query, string apiKey, int maxPages = 3)
        {
            JsonObject root = await PostAsync("/api/web-product-search", new JsonObject
            {
                ["query"] = query, ["api_key"] = apiKey, ["max_pages"] = maxPages
            });
            var resp = new WebSearchResponse { Model = Str(root["model"]) };
            if (root["results"] is JsonArray arr)
            {
                foreach (JsonNode? n in arr)
                {
                    if (n is not JsonObject o) continue;
                    var r = new WebProductResult
                    {
                        ProductName = Str(o["product_name"]), Manufacturer = Str(o["manufacturer"]), Category = Str(o["category"]),
                        Url = Str(o["url"]), Domain = Str(o["domain"]), DocumentKind = Str(o["document_kind"]),
                        Status = Str(o["status"]), Accessed = Str(o["accessed"]), Raw = (JsonObject)o.DeepClone()
                    };
                    if (o["values"] is JsonArray vals)
                    {
                        foreach (JsonNode? vn in vals)
                        {
                            if (vn is not JsonObject v) continue;
                            string notes = v["notes"] is JsonArray na ? string.Join("; ", na.Select(x => x?.ToString() ?? "")) : "";
                            r.Values.Add(new WebValue
                            {
                                Field = Str(v["field"]), ValueText = Num(v["value"]), Unit = Str(v["unit"]), Condition = Str(v["condition"]),
                                Quote = Str(v["quote"]), QuoteCheck = Str(v["quote_check"]), Notes = notes, Status = Str(v["status"])
                            });
                        }
                    }
                    resp.Results.Add(r);
                }
            }
            if (root["skipped"] is JsonArray sk)
                foreach (JsonNode? n in sk)
                    if (n is JsonObject s) resp.Skipped.Add($"{Str(s["url"])}: {Str(s["reason"])}");
            return resp;
        }

        /// <summary>Puts one web result into the team staging store (NEEDS_REVIEW). Returns the staged id.</summary>
        public static async Task<string> StageWebProductAsync(WebProductResult r)
        {
            JsonObject root = await PostAsync("/api/web-product-stage", new JsonObject { ["candidate"] = r.Raw.DeepClone() });
            return Str(root["staged"]?["staged_id"]);
        }

        private static readonly Dictionary<string, CarbonResult> CarbonCache = new();
        private static List<EpdInsulation>? _insulations;

        public static async Task<CarbonResult> GetAssemblyCarbonAsync(string assemblyId)
        {
            if (CarbonCache.TryGetValue(assemblyId, out CarbonResult? hit)) return hit;
            HttpResponseMessage res;
            try { res = await Http.GetAsync("/api/carbon/assembly/" + Uri.EscapeDataString(assemblyId)); }
            catch (HttpRequestException) { throw new InvalidOperationException("The AI backend is not running."); }
            using (res)
            {
                if ((int)res.StatusCode == 404 && !(await res.Content.ReadAsStringAsync()).Contains("not found"))
                    throw new InvalidOperationException("This backend has no carbon route yet. Re-run install.ps1 and restart the backend.");
                if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Backend error {(int)res.StatusCode}");
                CarbonResult r = ReadCarbon(JsonNode.Parse(await res.Content.ReadAsStringAsync())?.AsObject());
                CarbonCache[assemblyId] = r;
                return r;
            }
        }

        public static async Task<CarbonResult> GetLayersCarbonAsync(IEnumerable<WallLayerProduct> layers)
        {
            var arr = new JsonArray();
            foreach (WallLayerProduct l in layers)
                arr.Add(new JsonObject { ["variant_id"] = l.VariantId, ["thickness_mm"] = l.ThicknessMm, ["label"] = l.MaterialName, ["layer_index"] = l.Index });
            return ReadCarbon(await PostAsync("/api/carbon/layers", new JsonObject { ["layers"] = arr }));
        }

        public static async Task<List<EpdInsulation>> GetEpdInsulationsAsync()
        {
            if (_insulations != null) return _insulations;
            HttpResponseMessage res;
            try { res = await Http.GetAsync("/api/carbon/insulations"); }
            catch (HttpRequestException) { throw new InvalidOperationException("The AI backend is not running."); }
            using (res)
            {
                if (!res.IsSuccessStatusCode) throw new InvalidOperationException(
                    (int)res.StatusCode == 404 ? "This backend has no carbon route yet. Re-run install.ps1 and restart the backend." : $"Backend error {(int)res.StatusCode}");
                var list = new List<EpdInsulation>();
                if (JsonNode.Parse(await res.Content.ReadAsStringAsync())?["insulations"] is JsonArray a)
                    foreach (JsonNode? n in a)
                        if (n is JsonObject o)
                            list.Add(new EpdInsulation
                            {
                                ProductId = Str(o["product_id"]), ProductName = Str(o["product_name"]), Manufacturer = Str(o["manufacturer"]),
                                Family = Str(o["family"]), LambdaWmK = o["lambda_W_mK"]?.GetValue<double>() ?? 0, LambdaEvidence = Str(o["lambda_evidence"]),
                                GwpPerM3 = o["gwp_a1a3_kgco2e_m3"]?.GetValue<double>() ?? 0, Status = Str(o["status"]), Notes = Join(o["notes"]),
                                EpdReference = Str(o["epd_reference"]), EpdValidUntil = Str(o["epd_valid_until"]), SourceUrl = Str(o["source_url"]),
                                DatasetNote = Str(o["dataset_note"])
                            });
                _insulations = list;
                return list;
            }
        }

        private static CarbonResult ReadCarbon(JsonObject? o)
        {
            if (o == null) return new CarbonResult();
            var r = new CarbonResult
            {
                KgCo2eM2 = o["kgco2e_m2"]?.GetValue<double?>(), Status = Str(o["status"]),
                CoveredLayers = o["covered_layers"]?.GetValue<int>() ?? 0, TotalLayers = o["total_layers"]?.GetValue<int>() ?? 0,
                CoveredSum = o["covered_sum_kgco2e_m2"]?.GetValue<double?>()
            };
            if (o["layers"] is JsonArray a)
                foreach (JsonNode? n in a)
                    if (n is JsonObject l)
                        r.Layers.Add(new CarbonLayer
                        {
                            Label = Str(l["label"]), VariantId = Str(l["variant_id"]), KgCo2eM2 = l["kgco2e_m2"]?.GetValue<double?>(),
                            Status = Str(l["status"]), Method = Str(l["method"]), EpdReference = Str(l["epd_reference"]),
                            SourceUrl = Str(l["source_url"]), Notes = Join(l["notes"])
                        });
            return r;
        }

        private static string Join(JsonNode? n) => n is JsonArray a ? string.Join("; ", a.Select(x => x?.ToString() ?? "")) : Str(n);

        private static string Str(JsonNode? n) => n == null ? "" : n.GetValueKind() == System.Text.Json.JsonValueKind.String ? n.GetValue<string>() : n.ToString();

        private static string Num(JsonNode? n)
        {
            if (n == null) return "";
            if (n.GetValueKind() == System.Text.Json.JsonValueKind.Number)
                return n.GetValue<double>().ToString("0.####", CultureInfo.InvariantCulture);
            return Str(n);
        }
    }
}
