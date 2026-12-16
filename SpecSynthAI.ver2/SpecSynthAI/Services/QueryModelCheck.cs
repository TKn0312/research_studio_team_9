using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    // ver2 (2026-12-03), query -> model plan step 2: check the wall types placed in the Revit model against the
    // limits the AI Assistant understood from the last question (served by the ver2 backend at /api/last-query).
    // This file has no Revit API code, so the rules can be tested outside Revit.

    public enum QueryCheckStatus { Pass, Fail, CannotVerify }

    /// <summary>One limit from the query, e.g. max_thickness_mm &lt;= 150 mm.</summary>
    public sealed class QueryLimit
    {
        public string Field { get; init; } = "";
        public string Label { get; init; } = "";
        public string Operator { get; init; } = "";
        public double? Number { get; init; }
        public string Text { get; init; } = "";
        public string Unit { get; init; } = "";

        /// <summary>Revit wall Function the limit is for ("Exterior", "Interior"); empty = every wall (question limits).</summary>
        public string AppliesTo { get; init; } = "";

        /// <summary>Where the limit itself comes from (project requirement id, or CTE table / page / PDF). Empty for question limits.</summary>
        public string Evidence { get; init; } = "";

        public string Describe() => Operator == "contains"
            ? $"{Label} '{Text}'"
            : $"{Label} {Number?.ToString("0.###", CultureInfo.InvariantCulture)} {Unit}".Trim();
    }

    /// <summary>A catalogue wall returned for the last query (from the ver2 backend, with its evidence).</summary>
    public sealed class CatalogueMatch
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public double? ThicknessMm { get; init; }
        public double? UValue { get; init; }
        public double? TldDb { get; init; }
        public string Fire { get; init; } = "";
        public string DataStatus { get; init; } = "";
        public string SourceName { get; init; } = "";
        public string SourceTitle { get; init; } = "";
        public string SourceUrl { get; init; } = "";

        /// <summary>AGENTS.md: a value needs an evidence link. Computed templates have no source document.</summary>
        public bool HasEvidence => !string.IsNullOrWhiteSpace(SourceUrl);

        public string EvidenceText =>
            (HasEvidence ? $"{SourceName} – {SourceTitle}".Trim(' ', '–') : "No source document (computed template)") +
            $"; catalogue status {DataStatus}" + (Fire != "" ? $"; fire {Fire}" : "") +
            "; SpecSynth Production Catalogue v3.0";
    }

    public sealed class LastQuery
    {
        public string Query { get; init; } = "";
        public string AskedAt { get; init; } = "";
        public string Route { get; init; } = "";
        public List<QueryLimit> Limits { get; init; } = new();
        public int MatchCount { get; init; }
        public List<CatalogueMatch> Matches { get; init; } = new();
    }

    /// <summary>What the model says about one wall type (filled from Revit).</summary>
    public sealed class ModelWallFacts
    {
        public string TypeName { get; init; } = "";
        public long TypeId { get; init; }
        public string Function { get; init; } = "";
        public bool IsCurtainOrStacked { get; init; }
        public List<long> InstanceIds { get; init; } = new();
        public double? ThicknessMm { get; init; }
        public double? UValue { get; init; }
        public string UProblem { get; init; } = "";      // why no U-value (first calculation error), if any
        /// <summary>2026-12-16 (user: "the model still shows CANNOT VERIFY … change it to green as the selected wall is now a passing
        /// wall"): when <see cref="UValue"/> can't be calculated because a layer has no λ, the U from the layers that DO have a λ,
        /// the others counted as R = 0 (the same safe-side U ② Fix a wall shows). An upper bound: the real U is the same or lower.
        /// Null when <see cref="UValue"/> is known or no layer has a λ.</summary>
        public double? UValueUpperBound { get; init; }
        public double? TldDb { get; init; }
        public string TldParameter { get; init; } = "";  // name of the type parameter the TLD came from
        public string FireRating { get; init; } = "";    // Revit type parameter "Fire Rating" (text typed by the user)
        /// <summary>2026-12-14: finish walls on this wall's faces, checked with it as one wall ("" = none). Then
        /// <see cref="ThicknessMm"/> and <see cref="UValue"/> are for the whole wall and <see cref="CoreThicknessMm"/> is this type's own width.</summary>
        public string CombinedWith { get; init; } = "";
        public double? CoreThicknessMm { get; init; }
    }

    public sealed class QueryCheckItem
    {
        public string Requirement { get; init; } = "";
        public string ModelValue { get; init; } = "";
        public QueryCheckStatus Status { get; init; }
        public string Evidence { get; init; } = "";
    }

    public sealed class WallTypeCheckResult
    {
        public ModelWallFacts Facts { get; init; } = new();
        public List<QueryCheckItem> Items { get; init; } = new();
        public QueryCheckStatus Overall { get; init; }
    }

    public static class QueryCheckRules
    {
        /// <summary>Limits that only filter the catalogue (no matching property on a Revit wall type).</summary>
        public static readonly HashSet<string> CatalogueOnly = new(StringComparer.OrdinalIgnoreCase)
        {
            "max_lambda", "manufacturer_contains", "assembly_class"
        };

        public static string StatusText(QueryCheckStatus s) => s switch
        {
            QueryCheckStatus.Pass => "PASS",
            QueryCheckStatus.Fail => "FAIL",
            _ => "CANNOT VERIFY"
        };

        public static WallTypeCheckResult Check(ModelWallFacts f, IEnumerable<QueryLimit> limits)
        {
            var items = new List<QueryCheckItem>();
            string typeRef = $"Revit wall type '{f.TypeName}' (id {f.TypeId})";

            foreach (QueryLimit l in limits)
            {
                if (CatalogueOnly.Contains(l.Field)) continue;
                if (l.AppliesTo != "" && !string.Equals(l.AppliesTo, f.Function, StringComparison.OrdinalIgnoreCase)) continue;
                string req = l.Describe() + (l.AppliesTo != "" ? $" ({l.AppliesTo.ToLowerInvariant()} walls)" : "");
                int before = items.Count;

                if (f.IsCurtainOrStacked)
                {
                    items.Add(Cv(req, "—", $"{typeRef} is a curtain or stacked wall: no layer build-up to check."));
                    continue;
                }

                switch (l.Field)
                {
                    case "max_thickness_mm":
                    case "min_thickness_mm":
                        items.Add(Compare(req, f.ThicknessMm, l, "mm", "0.#",
                            $"{typeRef}, type parameter Width", "Wall type has no width."));
                        break;

                    case "max_u_value":
                        items.Add(f.UValue.HasValue
                            ? Compare(req, f.UValue, l, "W/m²K", "0.###",
                                $"Calculated by SpecSynth.AI ThermalEngine from the layers of {typeRef} " +
                                "(Rsi 0.13 + Σ d/λ + Rse 0.04; λ from the product catalogue or Revit thermal assets)", "")
                            : f.UValueUpperBound.HasValue ? UpperBound(req, f, l, typeRef)
                            : Cv(req, "no U-value",
                                $"{typeRef}: U-value cannot be calculated. {f.UProblem}".Trim()));
                        break;

                    case "min_tld":
                        items.Add(f.TldDb.HasValue
                            ? Compare(req, f.TldDb, l, "dB", "0.#", $"{typeRef}, type parameter '{f.TldParameter}'", "")
                            : Cv(req, "not in model",
                                $"{typeRef} has no TLD parameter. Revit has no built-in sound value; " +
                                "add a type parameter with 'TLD' in its name (dB) to check it."));
                        break;

                    case "max_mass_kg_m2":
                        items.Add(Cv(req, "not in model",
                            $"{typeRef}: mass per area is not read from the model (layer densities not checked)."));
                        break;

                    case "fire_resistance_contains":
                        items.Add(CheckFire(req, l.Text, f.FireRating, typeRef));
                        break;

                    default:
                        items.Add(Cv(req, "—", $"'{l.Field}' is not checked against the model."));
                        break;
                }

                // The requirement's own source goes with the result (AGENTS.md: every value has an evidence link).
                if (l.Evidence != "" && items.Count > before)
                {
                    QueryCheckItem it = items[^1];
                    items[^1] = new QueryCheckItem
                    {
                        Requirement = it.Requirement, ModelValue = it.ModelValue, Status = it.Status,
                        Evidence = it.Evidence + "; requirement: " + l.Evidence
                    };
                }
            }

            if (items.Count == 0 && limits.Any(l => l.AppliesTo != ""))
                items.Add(Cv("requirement for this wall", "—",
                    $"{typeRef} has Function '{f.Function}': none of the chosen requirements is for this kind of wall."));

            QueryCheckStatus overall =
                items.Count == 0 ? QueryCheckStatus.CannotVerify
                : items.Any(i => i.Status == QueryCheckStatus.Fail) ? QueryCheckStatus.Fail
                : items.Any(i => i.Status == QueryCheckStatus.CannotVerify) ? QueryCheckStatus.CannotVerify
                : QueryCheckStatus.Pass;

            return new WallTypeCheckResult { Facts = f, Items = items, Overall = overall };
        }

        private static QueryCheckItem Compare(string req, double? value, QueryLimit l, string unit, string fmt,
            string evidence, string missing)
        {
            if (!value.HasValue || !l.Number.HasValue)
                return Cv(req, "no value", missing == "" ? evidence : missing);

            double v = value.Value, limit = l.Number.Value;
            // Same direction as the catalogue filter in the team backend: "<=" for max, ">=" for min.
            bool ok = l.Operator == ">=" ? v >= limit : v <= limit;
            return new QueryCheckItem
            {
                Requirement = req,
                ModelValue = $"{v.ToString(fmt, CultureInfo.InvariantCulture)} {unit}",
                Status = ok ? QueryCheckStatus.Pass : QueryCheckStatus.Fail,
                Evidence = evidence
            };
        }

        private static QueryCheckItem CheckFire(string req, string wanted, string modelText, string typeRef)
        {
            string evidence = $"{typeRef}, type parameter 'Fire Rating' (typed in Revit, not a test certificate)";
            if (string.IsNullOrWhiteSpace(modelText))
                return Cv(req, "empty", $"{typeRef}: the 'Fire Rating' type parameter is empty.");

            double? want = FireMinutes(wanted), have = FireMinutes(modelText);
            if (want.HasValue && have.HasValue)
            {
                return new QueryCheckItem
                {
                    Requirement = req,
                    ModelValue = $"{modelText} (= {have:0} min)",
                    Status = have.Value >= want.Value ? QueryCheckStatus.Pass : QueryCheckStatus.Fail,
                    Evidence = evidence + $"; compared as {have:0} min against {want:0} min"
                };
            }
            if (modelText.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0)
                return new QueryCheckItem { Requirement = req, ModelValue = modelText, Status = QueryCheckStatus.Pass, Evidence = evidence };

            return Cv(req, modelText, evidence + $"; could not compare '{modelText}' with '{wanted}', check by hand.");
        }

        /// <summary>
        /// First number in a text parameter, e.g. "56 dB (D-56)" → 56, "Rw 52 / TLD 56" → 52.
        /// (Taking every digit would read "56 dB (D-56)" as 5656.)
        /// </summary>
        public static double? FirstNumber(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            Match m = Regex.Match(text, @"\d+(?:[.,]\d+)?");
            return m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                ? v : null;
        }

        /// <summary>Fire resistance duration in minutes from text such as "1 hour", "60 min", "EI 60", "REI 90", "2 hr".</summary>
        public static double? FireMinutes(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            Match m = Regex.Match(text, @"(\d+(?:\.\d+)?)\s*(?:h|hr|hrs|hour|hours)\b", RegexOptions.IgnoreCase);
            if (m.Success) return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60;
            m = Regex.Match(text, @"(\d+)\s*(?:min|mins|minutes)\b", RegexOptions.IgnoreCase);
            if (m.Success) return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            m = Regex.Match(text, @"\b(?:R|E|EI|REI|EW|REW)\s*-?\s*(\d+)\b", RegexOptions.IgnoreCase);
            if (m.Success) return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>
        /// Catalogue walls to offer for a wall type that does not PASS: the query's matches, closest in thickness to
        /// the model wall first (so the swap disturbs the plan least). Matches without a thickness go last.
        /// </summary>
        public static List<CatalogueMatch> OptionsFor(ModelWallFacts f, IEnumerable<CatalogueMatch> matches, int max = 3) =>
            matches
                .OrderBy(m => m.ThicknessMm.HasValue && f.ThicknessMm.HasValue
                    ? Math.Abs(m.ThicknessMm.Value - f.ThicknessMm.Value) : double.MaxValue)
                .ThenBy(m => m.UValue ?? double.MaxValue)
                .Take(max)
                .ToList();

        /// <summary>Plain-language gap between a catalogue wall and the model wall type, e.g. "136 mm (−61 mm vs model)".</summary>
        public static string Gap(CatalogueMatch m, ModelWallFacts f)
        {
            var parts = new List<string>();
            if (m.ThicknessMm.HasValue)
            {
                string t = $"{m.ThicknessMm.Value.ToString("0.#", CultureInfo.InvariantCulture)} mm";
                if (f.ThicknessMm.HasValue)
                {
                    double d = m.ThicknessMm.Value - f.ThicknessMm.Value;
                    t += Math.Abs(d) < 0.05 ? " (same as model)"
                        : $" ({(d > 0 ? "+" : "−")}{Math.Abs(d).ToString("0.#", CultureInfo.InvariantCulture)} mm vs model)";
                }
                parts.Add(t);
            }
            if (m.UValue.HasValue)
            {
                string u = $"U {m.UValue.Value.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K";
                if (f.UValue.HasValue)
                {
                    double d = m.UValue.Value - f.UValue.Value;
                    u += $" ({(d > 0 ? "+" : "−")}{Math.Abs(d).ToString("0.###", CultureInfo.InvariantCulture)} vs model)";
                }
                parts.Add(u);
            }
            if (m.TldDb.HasValue) parts.Add($"TLD {m.TldDb.Value.ToString("0.#", CultureInfo.InvariantCulture)} dB");
            if (m.Fire != "") parts.Add(m.Fire);
            return string.Join(" · ", parts);
        }

        /// <summary>
        /// 2026-12-16: max-U check with the safe-side U (layers without λ counted as R = 0). Upper bound ≤ limit → PASS (the real
        /// U is the same or lower, so it passes too). Upper bound above the limit → CANNOT VERIFY (the real U may still pass).
        /// Later the same day (user, Villa62 copy, wall changed on purpose to U ≤ 0.743: "i change the wall with failing value to
        /// check if the wall changes to red. but it does not change to red color. please fix"): upper bound above the limit → FAIL
        /// on the safe side: the wall is not shown to meet the limit (compliance has to be shown). The evidence says that the real U
        /// may be lower and that giving every layer a λ gives the exact check.
        /// </summary>
        private static QueryCheckItem UpperBound(string req, ModelWallFacts f, QueryLimit l, string typeRef)
        {
            double ub = f.UValueUpperBound!.Value;
            string ev = $"Safe-side U calculated by SpecSynth.AI ThermalEngine rule from the layers of {typeRef} that have a λ " +
                        "(Rsi 0.13 + Σ d/λ + Rse 0.04); layers without λ counted as R = 0, so the real U is the same or lower. " + f.UProblem;
            bool pass = l.Number.HasValue && l.Operator != ">=" && ub <= l.Number.Value;
            bool fail = l.Number.HasValue && l.Operator != ">=" && ub > l.Number.Value;
            return new QueryCheckItem
            {
                Requirement = req,
                ModelValue = $"≤ {ub.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K",
                Status = pass ? QueryCheckStatus.Pass : fail ? QueryCheckStatus.Fail : QueryCheckStatus.CannotVerify,
                Evidence = (pass ? ev
                    : fail ? ev + " FAIL on the safe side: the safe-side U is above the limit, so the wall is not shown to meet it. The real U may be lower; give every layer a λ for the exact check."
                    : ev + " The safe-side U cannot be compared with this limit.").Trim()
            };
        }

        private static QueryCheckItem Cv(string req, string modelValue, string evidence) => new()
        {
            Requirement = req, ModelValue = modelValue, Status = QueryCheckStatus.CannotVerify, Evidence = evidence
        };
    }

    /// <summary>What the OPTIMISE tab can take from a query (query -> model plan step 4).</summary>
    public sealed class OptimiserHandOff
    {
        public double? MaxWallThicknessMm { get; init; }
        public double? MaxUValue { get; init; }
        public List<string> Applied { get; init; } = new();
        public List<string> NotOptimised { get; init; } = new();

        public static OptimiserHandOff From(LastQuery q)
        {
            double? maxWall = null, maxU = null;
            var applied = new List<string>();
            var notOpt = new List<string>();
            foreach (QueryLimit l in q.Limits)
            {
                switch (l.Field)
                {
                    case "max_thickness_mm" when l.Number.HasValue:
                        maxWall = l.Number; applied.Add($"Maximum wall thickness = {l.Describe().Replace("max thickness ", "")} (constraint)");
                        break;
                    case "max_u_value" when l.Number.HasValue:
                        maxU = l.Number; applied.Add($"{l.Describe()}: every Pareto solution is marked PASS / FAIL after the run");
                        break;
                    case "min_tld": case "fire_resistance_contains": case "max_mass_kg_m2": case "min_thickness_mm":
                        notOpt.Add(l.Describe());
                        break;
                    // manufacturer / class / λ only filter the catalogue search.
                }
            }
            return new OptimiserHandOff { MaxWallThicknessMm = maxWall, MaxUValue = maxU, Applied = applied, NotOptimised = notOpt };
        }

        /// <summary>PASS = U at or below the query's max U (W/m²K).</summary>
        public static (int Pass, int Fail) CountAgainstMaxU(IEnumerable<double> uValues, double maxU) =>
            CountAtOrBelow(uValues, maxU, 0.0005);

        /// <summary>PASS = value at or below the limit (tolerance for rounding, e.g. 0.05 mm, 0.0005 W/m²K).</summary>
        public static (int Pass, int Fail) CountAtOrBelow(IEnumerable<double> values, double limit, double tolerance)
        {
            int pass = 0, fail = 0;
            foreach (double v in values) { if (v <= limit + tolerance) pass++; else fail++; }
            return (pass, fail);
        }
    }

    /// <summary>Reads the last question's limits from the ver2 AI backend.</summary>
    public static class LastQueryClient
    {
        private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://127.0.0.1:8000"), Timeout = TimeSpan.FromSeconds(10) };

        /// <returns>The last query, or null plus a reason.</returns>
        public static async Task<(LastQuery? Query, string Problem)> GetAsync()
        {
            HttpResponseMessage resp;
            try { resp = await Http.GetAsync("/api/last-query").ConfigureAwait(false); }
            catch (Exception ex) { return (null, "AI backend is offline (" + ex.Message + "). Start it in the Assistant pane."); }

            string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if ((int)resp.StatusCode == 404 && body.Contains("No query"))
                return (null, "Ask a question in the Assistant first.");
            if (!resp.IsSuccessStatusCode)
                return (null, "The AI backend has no /api/last-query (old version running). Restart the backend.");

            return (Parse(body), "");
        }

        public static LastQuery Parse(string json)
        {
            JsonNode root = JsonNode.Parse(json)!;
            var limits = new List<QueryLimit>();
            foreach (JsonNode? c in root["constraints"]?.AsArray() ?? new JsonArray())
            {
                if (c == null) continue;
                JsonNode? v = c["value"];
                double? num = null; string text = "";
                if (v is JsonValue jv && jv.TryGetValue(out double d)) num = d;
                else text = v?.ToString() ?? "";
                limits.Add(new QueryLimit
                {
                    Field = c["field"]?.GetValue<string>() ?? "",
                    Label = c["label"]?.GetValue<string>() ?? "",
                    Operator = c["operator"]?.GetValue<string>() ?? "",
                    Unit = c["unit"]?.GetValue<string>() ?? "",
                    Number = num,
                    Text = text
                });
            }
            return new LastQuery
            {
                Query = root["query"]?.GetValue<string>() ?? "",
                AskedAt = root["asked_at"]?.GetValue<string>() ?? "",
                Route = root["route"]?.GetValue<string>() ?? "",
                Limits = limits,
                MatchCount = root["matches"]?.AsArray().Count ?? 0,
                Matches = (root["matches"]?.AsArray() ?? new JsonArray()).Where(m => m != null).Select(m => new CatalogueMatch
                {
                    Id = Str(m!["assembly_id"]),
                    Name = Str(m["assembly_name"]),
                    Manufacturer = Str(m["manufacturer_name"]),
                    ThicknessMm = Num(m["total_thickness_mm"]),
                    UValue = Num(m["u_value_W_m2K"]),
                    TldDb = Num(m["sound_tld_dB"]),
                    Fire = Str(m["fire_resistance"]),
                    DataStatus = Str(m["data_status"]),
                    SourceName = Str(m["evidence"]?["source_name"]),
                    SourceTitle = Str(m["evidence"]?["source_title"]),
                    SourceUrl = Str(m["evidence"]?["source_url"])
                }).ToList()
            };
        }

        private static string Str(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s ?? "" : "";

        private static double? Num(JsonNode? n)
        {
            if (n is not JsonValue v) return null;
            if (v.TryGetValue(out double d)) return d;
            if (v.TryGetValue(out long l)) return l;
            return null;
        }
    }
}
