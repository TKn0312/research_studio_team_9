using SpecSynthAI.Requirements;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SpecSynthAI.Services
{
    /// <summary>Where the limits for the model check and the optimiser come from.</summary>
    public enum RequirementSource { Question, Project, Code }

    /// <summary>What separates the interior walls (DB-HE Tabla 3.2 has different limits per case).</summary>
    public enum InteriorCase { DifferentUse, SameUse, NotLimited }

    /// <summary>The user's choice, kept between Revit sessions (this computer only; nothing is written to the model).</summary>
    public sealed class RequirementChoice
    {
        public RequirementSource Source { get; set; } = RequirementSource.Code;
        public string Province { get; set; } = "";
        public double AltitudeM { get; set; }
        public InteriorCase Interior { get; set; } = InteriorCase.DifferentUse;

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpecSynthAI", "ver2_requirement_choice.json");

        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        public static RequirementChoice Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<RequirementChoice>(File.ReadAllText(FilePath), Json) ?? new RequirementChoice();
            }
            catch
            {
                // unreadable file: start fresh
            }
            return new RequirementChoice();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
            }
            catch
            {
                // not critical
            }
        }
    }

    /// <summary>One CTE parameter row (data\CTE_Dataset\data\parameters.csv).</summary>
    public sealed record CteParameter(string Id, string Doc, string Table, string Page, string Condition, double Value, string Unit);

    /// <summary>One climate-zone row (DB-HE Anejo B, climate_zones.csv).</summary>
    public sealed record CteClimateZone(string Province, string Zone, string WinterZone, double AltMin, double? AltMax, string Source);

    /// <summary>
    /// Reads the shared CTE dataset (single copy in studio\261122\data\CTE_Dataset; never duplicated).
    /// Only the rows needed for walls: U-limits of DB-HE Tabla 3.1.1.a and Tabla 3.2, and the climate zones.
    /// </summary>
    public sealed class CteData
    {
        public List<CteParameter> Parameters { get; } = new();
        public List<CteClimateZone> Zones { get; } = new();
        public string HeSourceUrl { get; private set; } = "";
        public string HeVersion { get; private set; } = "";
        public string Folder { get; private set; } = "";

        private static CteData? _cached;

        /// <summary>The data folder: specsynth_settings.json 'CteDatasetPath', else ..\data\CTE_Dataset\data next to the ver2 folder.</summary>
        public static string? FindFolder()
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(SpecSynthSettings.Current.CteDatasetPath)) candidates.Add(SpecSynthSettings.Current.CteDatasetPath);
            string root = SpecSynthSettings.Current.ResearchProjectRoot;   // ...\SpecSynthAI.ver2\Optimisation
            if (!string.IsNullOrWhiteSpace(root))
            {
                DirectoryInfo? d = new DirectoryInfo(root);
                for (int i = 0; i < 4 && d != null; i++, d = d.Parent)
                    candidates.Add(Path.Combine(d.FullName, "data", "CTE_Dataset", "data"));
            }
            return candidates.FirstOrDefault(c => File.Exists(Path.Combine(c, "parameters.csv")));
        }

        public static CteData? Load(out string problem)
        {
            problem = "";
            if (_cached != null) return _cached;
            string? folder = FindFolder();
            if (folder == null)
            {
                problem = "CTE dataset not found. Set 'CteDatasetPath' in " + SpecSynthSettings.FilePath +
                          " to the folder data\\CTE_Dataset\\data.";
                return null;
            }
            try
            {
                var data = new CteData { Folder = folder };
                foreach (var r in Csv.Read(Path.Combine(folder, "parameters.csv")))
                {
                    string table = r.Get("source_table");
                    if (table is not ("Tabla 3.1.1.a-HE1" or "Tabla 3.2-HE1")) continue;
                    if (!double.TryParse(r.Get("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;
                    data.Parameters.Add(new CteParameter(r.Get("param_id"), r.Get("doc_id"), table, r.Get("page"), r.Get("condition"), v, r.Get("unit")));
                }
                foreach (var r in Csv.Read(Path.Combine(folder, "climate_zones.csv")))
                {
                    double.TryParse(r.Get("altitude_min_m"), NumberStyles.Float, CultureInfo.InvariantCulture, out double lo);
                    double? hi = double.TryParse(r.Get("altitude_max_m"), NumberStyles.Float, CultureInfo.InvariantCulture, out double h) ? h : null;
                    data.Zones.Add(new CteClimateZone(r.Get("province"), r.Get("climate_zone"), r.Get("winter_zone"), lo, hi, r.Get("source")));
                }
                foreach (var r in Csv.Read(Path.Combine(folder, "documents.csv")))
                    if (r.Get("doc_id") == "DB-HE") { data.HeSourceUrl = r.Get("source_url"); data.HeVersion = r.Get("version"); }
                if (data.Parameters.Count == 0 || data.Zones.Count == 0)
                {
                    problem = "CTE dataset found but it has no wall U-limits or climate zones: " + folder;
                    return null;
                }
                return _cached = data;
            }
            catch (Exception ex)
            {
                problem = "Couldn't read the CTE dataset: " + ex.Message;
                return null;
            }
        }

        public IEnumerable<string> Provinces() => Zones.Select(z => z.Province).Distinct().OrderBy(p => p, StringComparer.CurrentCulture);

        public CteClimateZone? ZoneFor(string province, double altitudeM) =>
            Zones.Where(z => z.Province == province)
                 .FirstOrDefault(z => altitudeM >= z.AltMin - 1e-9 && (z.AltMax == null || altitudeM <= z.AltMax.Value + 0.999));

        /// <summary>DB-HE U-limit for one wall case in a winter zone (α written as "α" in the dataset).</summary>
        public CteParameter? Limit(string table, string conditionStart, string winterZone) =>
            Parameters.FirstOrDefault(p => p.Table == table &&
                                           p.Condition.StartsWith(conditionStart, StringComparison.OrdinalIgnoreCase) &&
                                           p.Condition.EndsWith("zona climática de invierno " + winterZone, StringComparison.Ordinal));
    }

    /// <summary>Builds the limits (same shape as a question's limits) from the chosen source.</summary>
    public static class RequirementBuilder
    {
        public const string ExteriorCase = "Muros y suelos en contacto con el aire exterior";
        public const string DifferentUseCase = "Entre unidades de distinto uso";
        public const string SameUseCase = "Entre unidades del mismo uso; particiones verticales";

        /// <summary>
        /// Limits for the chosen source. For Question the question's limits are returned as they are.
        /// Project / Code give one max U per wall Function; the question's catalogue matches are kept (used for options).
        /// </summary>
        public static (LastQuery? Limits, string Problem, string Summary) Build(RequirementChoice c, LastQuery? question)
        {
            switch (c.Source)
            {
                case RequirementSource.Question:
                    return question == null
                        ? (null, "Ask a question in step 1 first, or choose Project or Building code.", "")
                        : (question, "", $"Your question “{question.Query}”");

                case RequirementSource.Project:
                {
                    ProjectRequirement ext = ProjectRequirementsStore.LoadExternalWallUValue();
                    ProjectRequirement inn = ProjectRequirementsStore.LoadInternalWallUValue();
                    bool saved = File.Exists(ProjectRequirementsStore.FilePath);
                    string where = saved ? $"saved in {ProjectRequirementsStore.FilePath}" : "default value, not yet saved by the project team";
                    var limits = new List<QueryLimit>
                    {
                        ULimit(ext.MaximumAllowedValue, "Exterior", $"Project requirement {ext.RequirementId} ({ext.Description}), {where}"),
                        ULimit(inn.MaximumAllowedValue, "Interior", $"Project requirement {inn.RequirementId} ({inn.Description}), {where}")
                    };
                    // 2026-12-13: optional wall thickness (min / max, mm) from the same file. The model check
                    // (QueryCheckRules) and the Fix options (OptimiserHandOff max wall) already understand these fields.
                    // Embodied carbon is not added here: the model check cannot read carbon, it is compared where the
                    // whole-wall EPD carbon is known (see ProjectCarbonLimit).
                    foreach (var (function, max, min) in new[]
                    {
                        ("Exterior", OptionalRequirement.ExteriorMaxThickness, OptionalRequirement.ExteriorMinThickness),
                        ("Interior", OptionalRequirement.InteriorMaxThickness, OptionalRequirement.InteriorMinThickness)
                    })
                    {
                        if (ProjectRequirementsStore.LoadOptional(min) is ProjectRequirement lo)
                            limits.Add(ThicknessLimit("min_thickness_mm", "min thickness", ">=", lo, function, where));
                        if (ProjectRequirementsStore.LoadOptional(max) is ProjectRequirement hi)
                            limits.Add(ThicknessLimit("max_thickness_mm", "max thickness", "<=", hi, function, where));
                    }
                    return (Wrap("Project requirements", limits, question), "", "Project requirements" + (saved ? "" : " (defaults)"));
                }

                default:
                {
                    CteData? cte = CteData.Load(out string problem);
                    if (cte == null) return (null, problem, "");
                    if (c.Province == "") return (null, "Choose the project's province to find its CTE climate zone.", "");
                    CteClimateZone? zone = cte.ZoneFor(c.Province, c.AltitudeM);
                    if (zone == null) return (null, $"No CTE climate zone for {c.Province} at {c.AltitudeM:0} m.", "");

                    var limits = new List<QueryLimit>();
                    string zoneText = $"{c.Province}, {c.AltitudeM:0} m → climate zone {zone.Zone} ({zone.Source})";
                    CteParameter? ext = cte.Limit("Tabla 3.1.1.a-HE1", ExteriorCase, zone.WinterZone);
                    if (ext != null) limits.Add(ULimit(ext.Value, "Exterior", Evidence(cte, ext, zoneText)));
                    if (c.Interior != InteriorCase.NotLimited)
                    {
                        CteParameter? inn = cte.Limit("Tabla 3.2-HE1", c.Interior == InteriorCase.DifferentUse ? DifferentUseCase : SameUseCase, zone.WinterZone);
                        if (inn != null) limits.Add(ULimit(inn.Value, "Interior", Evidence(cte, inn, zoneText)));
                    }
                    if (limits.Count == 0) return (null, $"No DB-HE wall limit found for winter zone {zone.WinterZone}.", "");
                    return (Wrap($"CTE DB-HE, zone {zone.Zone}", limits, question), "", $"Building code CTE · zone {zone.Zone}");
                }
            }
        }

        private static string Evidence(CteData cte, CteParameter p, string zoneText) =>
            $"CTE {p.Doc} ({cte.HeVersion}) {p.Table}, p. {p.Page}, {p.Id}: “{p.Condition}” ≤ {p.Value.ToString("0.###", CultureInfo.InvariantCulture)} {p.Unit}; " +
            $"{zoneText}; {cte.HeSourceUrl}";

        private static QueryLimit ThicknessLimit(string field, string label, string op, ProjectRequirement r, string appliesTo, string where) => new()
        {
            Field = field, Label = label, Operator = op, Number = r.MaximumAllowedValue, Unit = "mm",
            AppliesTo = appliesTo, Evidence = $"Project requirement {r.RequirementId} ({r.Description}), {where}"
        };

        /// <summary>
        /// 2026-12-13: the project's embodied-carbon limit (kg CO2e/m², EPD GWP-total A1–A3) for a wall Function, or null
        /// when the rules are not the project requirements, the Function is not Exterior / Interior, or no limit is set.
        /// </summary>
        public static ProjectRequirement? ProjectCarbonLimit(RequirementChoice c, string function)
        {
            if (c.Source != RequirementSource.Project || OptionalRequirement.Carbon(function) is not OptionalRequirement spec) return null;
            try { return ProjectRequirementsStore.LoadOptional(spec); }
            catch { return null; }   // unreadable file: Build reports it through the U-value rows
        }

        private static QueryLimit ULimit(double value, string appliesTo, string evidence) => new()
        {
            Field = "max_u_value", Label = "max U", Operator = "<=", Number = value, Unit = "W/m²K",
            AppliesTo = appliesTo, Evidence = evidence
        };

        private static LastQuery Wrap(string name, List<QueryLimit> limits, LastQuery? question) => new()
        {
            Query = name, Route = "requirements", Limits = limits,
            MatchCount = question?.MatchCount ?? 0, Matches = question?.Matches ?? new List<CatalogueMatch>()
        };

        /// <summary>Only the limits for one wall Function (for the optimiser, which works on one picked wall).</summary>
        public static LastQuery ForFunction(LastQuery q, string function) => new()
        {
            Query = q.Query, Route = q.Route, MatchCount = q.MatchCount, Matches = q.Matches,
            Limits = q.Limits.Where(l => l.AppliesTo == "" || string.Equals(l.AppliesTo, function, StringComparison.OrdinalIgnoreCase)).ToList()
        };
    }

    /// <summary>Minimal CSV reader (quoted fields, commas inside quotes, UTF-8 with BOM).</summary>
    internal static class Csv
    {
        public sealed class Row
        {
            private readonly Dictionary<string, string> _v;
            public Row(Dictionary<string, string> v) => _v = v;
            public string Get(string key) => _v.TryGetValue(key, out string? s) ? s : "";
        }

        public static IEnumerable<Row> Read(string path)
        {
            if (!File.Exists(path)) yield break;
            using var reader = new StreamReader(path, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            List<string>? header = null;
            foreach (List<string> fields in Records(reader))
            {
                if (header == null) { header = fields.Select(h => h.Trim('﻿', ' ')).ToList(); continue; }
                var d = new Dictionary<string, string>();
                for (int i = 0; i < header.Count; i++) d[header[i]] = i < fields.Count ? fields[i] : "";
                yield return new Row(d);
            }
        }

        private static IEnumerable<List<string>> Records(StreamReader r)
        {
            var fields = new List<string>();
            var sb = new System.Text.StringBuilder();
            bool quoted = false;
            int ch;
            while ((ch = r.Read()) != -1)
            {
                char c = (char)ch;
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (r.Peek() == '"') { sb.Append('"'); r.Read(); }
                        else quoted = false;
                    }
                    else sb.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { fields.Add(sb.ToString()); sb.Clear(); }
                else if (c == '\n')
                {
                    fields.Add(sb.ToString().TrimEnd('\r')); sb.Clear();
                    yield return fields;
                    fields = new List<string>();
                }
                else sb.Append(c);
            }
            if (sb.Length > 0 || fields.Count > 0) { fields.Add(sb.ToString().TrimEnd('\r')); yield return fields; }
        }
    }
}
