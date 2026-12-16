using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    /// <summary>One catalogue wall near the Revit wall (backend /api/similar-walls, similar_walls_ver2.py).</summary>
    public sealed class SimilarWall
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public string Kind { get; init; } = "";
        public double? ThicknessMm { get; init; }
        public double? U { get; init; }
        public string Status { get; init; } = "";
        public string Group { get; init; } = "";
        public double Distance { get; init; }
        public bool? Passes { get; init; }
        /// <summary>2026-12-14: interior / exterior / both / "" (not known; older backend).</summary>
        public string Use { get; init; } = "";
    }

    /// <summary>2026-12-14: what the backend did with the wall's use (the "function" block; empty from an older backend).</summary>
    public sealed class SimilarFunctionInfo
    {
        public string WallUse { get; init; } = "";
        public string Rule { get; init; } = "";
        public int HiddenReal { get; init; }
        public int HiddenComputed { get; init; }
        /// <summary>Catalogue walls for this use that have no thickness / U, so they can't be placed or checked.</summary>
        public int UnplacedCount { get; init; }
        public string UnplacedNote { get; init; } = "";
        public string UnplacedSource { get; init; } = "";
        public List<(string Name, string Rating, string Certificates, string Evidence)> UnplacedExamples { get; } = new();
    }

    /// <summary>One track: real walls (library groups R) or computed walls (clusters W, PRELIMINARY).</summary>
    public sealed class SimilarTrack
    {
        public string Group { get; init; } = "";
        public string GroupLabel { get; init; } = "";
        public int GroupVotes { get; init; }
        public int Compared { get; init; }
        public List<SimilarWall> Nearest { get; } = new();
        public List<SimilarWall> Passing { get; } = new();
    }

    public sealed class SimilarWallsResult
    {
        public string Method { get; init; } = "";
        public bool UsedU { get; init; }
        public SimilarTrack Real { get; init; } = new();
        public SimilarTrack Computed { get; init; } = new();
        public Dictionary<string, string> Groups { get; } = new();
        /// <summary>Catalogue walls to draw: thickness mm, U W/m²K, group code (all real + a sample of computed).</summary>
        public List<(double T, double U, string Group)> Points { get; } = new();
        /// <summary>The wall behind each point (same order as Points); null when the backend is older and sends none.</summary>
        public List<SimilarWall?> PointWalls { get; } = new();
        /// <summary>2026-12-14: the wall-use filter the backend applied (null from an older backend).</summary>
        public SimilarFunctionInfo? Function { get; init; }
    }

    /// <summary>
    /// "Where does my wall sit among the catalogue walls?" (Fix dialog, 2026-12-09). Read-only; the backend compares
    /// thickness and U only, so the answer is "nearest group", not the clustering model itself (see the method text).
    /// </summary>
    public static class SimilarWallsClient
    {
        private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://127.0.0.1:8000"), Timeout = TimeSpan.FromSeconds(20) };

        /// <param name="wallUse">2026-12-14: "exterior" / "interior" (WallUseRule.OfWall) to compare only catalogue walls for
        /// that use; null or "" = all walls, as before.</param>
        public static async Task<SimilarWallsResult> GetAsync(double thicknessMm, double? u, double? maxU, double? maxThicknessMm, string? wallUse = null)
        {
            var payload = new JsonObject
            {
                ["thickness_mm"] = thicknessMm, ["u_value"] = u, ["max_u"] = maxU, ["max_thickness_mm"] = maxThicknessMm, ["k"] = 6
            };
            if (!string.IsNullOrEmpty(wallUse)) payload["wall_use"] = wallUse;
            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using HttpResponseMessage res = await Http.PostAsync("/api/similar-walls", content);
            string text = await res.Content.ReadAsStringAsync();
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound || res.StatusCode == System.Net.HttpStatusCode.MethodNotAllowed)
                throw new InvalidOperationException("The running AI backend is older than this add-in. Restart it (close Revit, or stop Start-AI-Backend) to get 'similar walls'.");
            if (JsonNode.Parse(text) is not JsonObject root) throw new InvalidOperationException("Unexpected answer from the backend.");
            if (!res.IsSuccessStatusCode) throw new InvalidOperationException(root["error"]?.GetValue<string>() ?? res.ReasonPhrase ?? "error");

            var r = new SimilarWallsResult
            {
                Method = Str(root, "method"), UsedU = root["used_u"]?.GetValue<bool>() ?? false,
                Real = Track(root["real"] as JsonObject), Computed = Track(root["computed"] as JsonObject),
                Function = FunctionInfo(root["function"] as JsonObject)
            };
            if (root["groups"] is JsonObject g) foreach (var kv in g) r.Groups[kv.Key] = kv.Value?.GetValue<string>() ?? "";
            if (root["points"] is JsonArray pts)
                foreach (JsonNode? n in pts)
                    if (n is JsonArray a && a.Count >= 3 && Num(a[0]) is double t && Num(a[1]) is double uu)
                    {
                        r.Points.Add((t, uu, a[2]?.GetValue<string>() ?? ""));
                        // 2026-12-13: the wall behind the dot (newer backend), so a dot can be selected; null = older backend
                        r.PointWalls.Add(a.Count >= 9 ? new SimilarWall
                        {
                            Id = a[3]?.ToString() ?? "", Name = a[4]?.ToString() ?? "", Manufacturer = a[5]?.ToString() ?? "",
                            Kind = a[6]?.ToString() ?? "", Status = a[7]?.ToString() ?? "", ThicknessMm = t, U = uu,
                            Group = a[2]?.GetValue<string>() ?? "", Passes = a[8] is JsonValue pv && pv.TryGetValue(out bool pb) ? pb : null,
                            Use = a.Count >= 10 ? a[9]?.ToString() ?? "" : ""
                        } : null);
                    }
            return r;
        }

        private static SimilarFunctionInfo? FunctionInfo(JsonObject? o)
        {
            if (o == null) return null;
            var un = o["unplaced"] as JsonObject;
            var f = new SimilarFunctionInfo
            {
                WallUse = Str(o, "wall_use"), Rule = Str(o, "rule"),
                HiddenReal = (int)(Num(o["hidden_real"]) ?? 0), HiddenComputed = (int)(Num(o["hidden_computed"]) ?? 0),
                UnplacedCount = un == null ? 0 : (int)(Num(un["count"]) ?? 0),
                UnplacedNote = un == null ? "" : Str(un, "note"), UnplacedSource = un == null ? "" : Str(un, "source")
            };
            if (un?["examples"] is JsonArray ex)
                foreach (JsonNode? n in ex)
                    if (n is JsonObject e)
                    {
                        string certs = e["certificates"] is JsonArray ca ? string.Join(", ", ca.Select(c => c?.ToString() ?? "")) : "";
                        f.UnplacedExamples.Add((Str(e, "name"), Str(e, "rating"), certs, Str(e, "evidence")));
                    }
            return f;
        }

        private static SimilarTrack Track(JsonObject? o)
        {
            if (o == null) return new SimilarTrack();
            var t = new SimilarTrack
            {
                Group = Str(o, "group"), GroupLabel = Str(o, "group_label"),
                GroupVotes = (int)(Num(o["group_votes"]) ?? 0), Compared = (int)(Num(o["compared"]) ?? 0)
            };
            Fill(o["nearest"] as JsonArray, t.Nearest);
            Fill(o["passing"] as JsonArray, t.Passing);
            return t;
        }

        private static void Fill(JsonArray? arr, List<SimilarWall> list)
        {
            if (arr == null) return;
            foreach (JsonNode? n in arr)
                if (n is JsonObject w)
                    list.Add(new SimilarWall
                    {
                        Id = Str(w, "id"), Name = Str(w, "name"), Manufacturer = Str(w, "manufacturer"), Kind = Str(w, "kind"),
                        ThicknessMm = Num(w["thickness_mm"]), U = Num(w["u"]), Status = Str(w, "status"), Group = Str(w, "group"),
                        Distance = Num(w["distance"]) ?? 0, Passes = w["passes"] is JsonValue p && p.TryGetValue(out bool b) ? b : null,
                        Use = Str(w, "use")
                    });
        }

        private static string Str(JsonObject o, string k) => o[k] is JsonValue v && v.TryGetValue(out string? s) ? s ?? "" : "";

        private static double? Num(JsonNode? n) => n is JsonValue v && v.TryGetValue(out double d) ? d : null;
    }
}
