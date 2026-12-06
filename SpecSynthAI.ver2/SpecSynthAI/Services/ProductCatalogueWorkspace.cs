using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SpecSynthAI.Models;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Catalogue workspace behind the Material Importer ("Construction Product Intelligence").
    ///
    /// Primary input: the SpecSynth Unified Master Catalogue (master-1.0) Revit export —
    /// products.json with the sibling variants.json and sources.json. Any other dataset the
    /// library already reads (seed v1.0.0, Production Catalogue v3.0) is loaded through
    /// <see cref="ProductLibraryService"/> as a fallback.
    ///
    /// Every catalogue variant gets an automatic, variant-level assessment:
    ///   INCOMPLETE  – identity, a positive thickness or a positive λ is missing on the variant;
    ///   BLOCKED     – the data is present but not traceable: no / unresolved / non-evidence source,
    ///                 a λ whose evidence status is only typical / approximate / range, a preliminary
    ///                 record, or a name Revit cannot use;
    ///   ELIGIBLE    – required values are present and every linked source resolves to evidence.
    /// "Eligible" is a dataset-readiness status, not an independent manufacturer audit. Values are
    /// copied as published; nothing is estimated, and published data_status is never rewritten.
    /// </summary>
    public static class ProductCatalogueWorkspace
    {
        public const string AssessmentMeaning =
            "'verified' means the required import data is present and traceable; it is not a claim of independent manufacturer auditing.";

        private static readonly char[] RevitForbidden = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };

        /// <summary>Variant-level numeric fields offered in filter and sort, in display order.</summary>
        private static readonly string[] VariantNumericFields =
        {
            "thickness_mm", "thermal_conductivity_W_mK", "thermal_resistance_m2K_W",
            "compressive_strength_kPa", "density_kg_m3", "mass_per_area_kg_m2"
        };

        public static CatalogueWorkspace Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Catalogue path is required.", nameof(path));
            if (!File.Exists(path)) throw new FileNotFoundException("Catalogue file not found.", path);

            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            JsonObject root = JsonNode.Parse(File.ReadAllText(path), documentOptions: options) as JsonObject
                ?? throw new InvalidDataException("Catalogue root must be a JSON object.");

            CatalogueWorkspace ws = MasterCatalogueAdapter.IsMasterExport(root) &&
                                    File.Exists(Path.Combine(Path.GetDirectoryName(path) ?? "", "variants.json"))
                ? LoadMaster(path, root, options)
                : LoadFallback(path);

            foreach (CatalogueProduct p in ws.Products)
                foreach (CatalogueVariant v in p.Variants)
                    v.Assessment = Assess(p, v, ws);

            ws.NumericProperties = ws.Products
                .SelectMany(p => p.Properties.Where(x => x.Usable && x.Number.HasValue).Select(x => x.Name))
                .Concat(VariantNumericFields.Where(f => ws.Products.Any(p => p.Variants.Any(v => v.Number(f).HasValue))))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(n => Array.IndexOf(VariantNumericFields, n) is int i && i >= 0 ? i : 100)
                .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            ws.FilterProperties = ws.Products
                .SelectMany(p => p.Properties.Where(x => x.Usable).Select(x => x.Name))
                .Concat(ws.NumericProperties)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return ws;
        }

        // ------------------------------------------------------------------ master-1.0

        private static CatalogueWorkspace LoadMaster(string path, JsonObject root, JsonDocumentOptions options)
        {
            string dir = Path.GetDirectoryName(path) ?? "";
            JsonArray Sibling(string file, string key)
            {
                string p = Path.Combine(dir, file);
                if (!File.Exists(p)) return new JsonArray();
                return (JsonNode.Parse(File.ReadAllText(p), documentOptions: options) as JsonObject)?[key] as JsonArray ?? new JsonArray();
            }

            JsonObject meta = root["dataset_metadata"] as JsonObject ?? new JsonObject();
            var ws = new CatalogueWorkspace
            {
                DatasetName = Str(meta, "dataset_name") ?? "SpecSynth Unified Master Catalogue",
                DatasetVersion = Str(meta, "dataset_version") ?? "unknown",
                ReleaseStatus = Str(meta, "release_status") ?? "",
                NullPolicy = Str(meta, "null_policy") ?? "",
                SourcePath = path,
                Format = "master-1.0 Revit export (products + variants + sources)"
            };

            foreach (JsonObject s in Sibling("sources.json", "sources").OfType<JsonObject>())
            {
                string? id = Str(s, "source_id");
                if (id == null || ws.Sources.ContainsKey(id)) continue;
                ws.Sources[id] = new CatalogueSource
                {
                    Id = id,
                    Publisher = Str(s, "publisher") ?? "",
                    Document = Str(s, "document") ?? "",
                    Url = Str(s, "url") ?? "",
                    SourceType = Str(s, "source_type") ?? "",
                    EvidenceRole = Str(s, "evidence_role") ?? "",
                    Accessed = Str(s, "accessed") ?? "",
                    Supports = Strings(s["supports"]),
                    Raw = s
                };
            }

            var variantsByProduct = Sibling("variants.json", "variants").OfType<JsonObject>()
                .Where(v => Str(v, "product_id") != null)
                .GroupBy(v => Str(v, "product_id")!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

            foreach (JsonObject p in (root["products"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                var product = new CatalogueProduct
                {
                    Id = Str(p, "product_id") ?? "",
                    Name = Str(p, "product_name") ?? "",
                    Manufacturer = Str(p, "manufacturer") ?? "",
                    Category = Str(p, "category") ?? Str(p, "material_category_label") ?? "",
                    MaterialFamily = Str(p, "material_family") ?? "",
                    DataStatus = Str(p, "data_status") ?? "",
                    DataStatusBasis = Str(p, "data_status_basis") ?? "",
                    RecordStatus = Str(p, "record_status") ?? "",
                    RecordOrigin = Str(p, "record_origin") ?? "",
                    DatasetVersionAdded = Str(p, "dataset_version_added") ?? "",
                    ProvenanceChannel = Str(p, "provenance_channel") ?? "",
                    Market = Str(p, "market") ?? "",
                    MaterialGroup = Str(p, "material_category_label") ?? Str(p, "material_category_group") ?? "",
                    Notes = Str(p, "notes") ?? "",
                    QaFlags = Strings(p["qa_flags"]),
                    Applications = Strings(p["applications_declared"]),
                    SourceIds = Strings(p["source_ids"]),
                    Environmental = p["environmental"] as JsonObject,
                    Raw = p
                };
                if (p["properties"] is JsonObject props)
                    foreach (var (name, node) in props)
                        if (node is JsonObject prop) product.Properties.Add(ReadProperty(name, prop));

                foreach (JsonObject v in variantsByProduct.TryGetValue(product.Id, out var list) ? list : new List<JsonObject>())
                    product.Variants.Add(ReadVariant(v, product.Id));
                product.Variants.Sort((a, b) => Nullable.Compare(a.ThicknessMm, b.ThicknessMm));
                ws.Products.Add(product);
            }
            return ws;
        }

        private static CatalogueVariant ReadVariant(JsonObject v, string productId) => new()
        {
            Id = Str(v, "variant_id") ?? "",
            ProductId = Str(v, "product_id") ?? productId,
            Name = Str(v, "variant_name") ?? "",
            ThicknessMm = Num(v, "thickness_mm"),
            ThermalConductivityWmK = Num(v, "thermal_conductivity_W_mK"),
            DeclaredResistanceM2KW = Num(v, "thermal_resistance_m2K_W") ?? Num(v, "declared_thermal_resistance_m2K_W"),
            RStatus = Str(v, "r_status") ?? "",
            ProductCode = Str(v, "product_code") ?? "",
            VariantSourceStatus = Str(v, "variant_source_status") ?? Str(v, "variant_status") ?? "",
            DataStatus = Str(v, "data_status") ?? "",
            Notes = Str(v, "variant_notes") ?? Str(v, "notes") ?? "",
            SourceIds = Strings(v["source_ids"]),
            QaFlags = Strings(v["qa_flags"]),
            Raw = v
        };

        private static CatalogueProperty ReadProperty(string name, JsonObject prop)
        {
            JsonNode? value = prop["value"];
            string status = Str(prop, "status") ?? "";
            return new CatalogueProperty
            {
                Name = name,
                Value = value switch
                {
                    null => "",
                    JsonValue jv when jv.TryGetValue(out string? s) => s ?? "",
                    JsonValue jv => jv.ToJsonString(),
                    _ => value.ToJsonString()
                },
                Number = value is JsonValue nv && nv.TryGetValue(out double d) && double.IsFinite(d) ? d : null,
                Unit = Str(prop, "unit") ?? "",
                Status = status,
                EvidenceId = Str(prop, "evidence_id") ?? string.Join(", ", Strings(prop["evidence_ids"])),
                Conditions = Str(prop, "conditions") ?? Str(prop, "note") ?? "",
                Usable = value != null && IsDeclaredStatus(status, allowApproximate: true)
            };
        }

        // ------------------------------------------------------------------ fallback (seed / v3 / legacy)

        private static CatalogueWorkspace LoadFallback(string path)
        {
            ProductLibraryLoadResult lib = ProductLibraryService.Load(path);
            var ws = new CatalogueWorkspace
            {
                DatasetName = lib.DatasetName,
                DatasetVersion = lib.DatasetVersion,
                SourcePath = path,
                Format = "unified product dataset (read through the product library)"
            };

            foreach (MaterialLibraryRecord r in lib.Records)
            {
                JsonObject raw = r.RawJson;
                JsonObject verification = raw["verification"] as JsonObject ?? new JsonObject();
                JsonObject classification = raw["classification"] as JsonObject ?? new JsonObject();
                var product = new CatalogueProduct
                {
                    Id = r.ProductId,
                    Name = r.ProductName,
                    Manufacturer = r.Manufacturer,
                    Category = r.Category,
                    MaterialFamily = Str(classification, "material_family") ?? "",
                    DataStatus = string.IsNullOrWhiteSpace(r.RecordStatus) ? "" : r.RecordStatus.ToUpperInvariant(),
                    DataStatusBasis = Str(verification, "data_status_basis") ?? "",
                    RecordStatus = r.RecordStatus,
                    MaterialGroup = Str(classification, "material_category_label") ?? "",
                    QaFlags = Strings(verification["qa_flags"]),
                    Applications = Strings(classification["applications"]),
                    RevitMaterialName = r.RevitMaterialName,
                    Raw = raw
                };

                if (raw["properties"] is JsonObject groups)
                    foreach (var (groupName, groupNode) in groups)
                        if (groupNode is JsonObject group)
                            foreach (var (name, node) in group)
                                if (node is JsonObject prop && name != "available_thicknesses_mm")
                                {
                                    CatalogueProperty cp = ReadProperty(name, prop);
                                    cp.Group = groupName;
                                    if (groupName == "excluded") cp.Usable = false;
                                    product.Properties.Add(cp);
                                }

                if (raw["available_variants"] is JsonArray variants)
                    foreach (JsonObject v in variants.OfType<JsonObject>())
                        product.Variants.Add(ReadVariant(v, r.ProductId));
                product.Variants.Sort((a, b) => Nullable.Compare(a.ThicknessMm, b.ThicknessMm));

                // A complete standalone record keeps the library's existing import path.
                if (product.Variants.Count == 0)
                {
                    product.StandaloneDiagnostics = ProductLibraryService.EvaluateImportDiagnostics(r).Select(d => $"{d.Group}: {d.Message}").ToList();
                    if (product.StandaloneDiagnostics.Count == 0) product.StandaloneImport = r.ImportProduct;
                }
                ws.Products.Add(product);
            }
            return ws;
        }

        // ------------------------------------------------------------------ assessment

        public static VariantAssessment Assess(CatalogueProduct product, CatalogueVariant v, CatalogueWorkspace ws)
        {
            var a = new VariantAssessment();

            if (string.IsNullOrWhiteSpace(product.Id)) a.Incomplete.Add("Product ID is missing.");
            if (string.IsNullOrWhiteSpace(product.Name)) a.Incomplete.Add("Product name is missing.");
            if (string.IsNullOrWhiteSpace(product.Manufacturer)) a.Incomplete.Add("Manufacturer is missing.");
            if (string.IsNullOrWhiteSpace(product.Category)) a.Incomplete.Add("Product category is missing.");
            if (string.IsNullOrWhiteSpace(v.Id)) a.Incomplete.Add("Variant ID is missing.");
            if (!IsPositiveFinite(v.ThicknessMm)) a.Incomplete.Add("A positive finite variant thickness is not supplied.");
            if (!IsPositiveFinite(v.ThermalConductivityWmK)) a.Incomplete.Add("A positive finite variant thermal conductivity is not supplied.");

            // Source traceability. Since 2026-12-05 (user decision) a missing or unresolved source is a WARNING,
            // not a block: the variant can be imported, and the warning is written into the Revit material's source text.
            if (v.SourceIds.Count == 0)
                a.Warnings.Add("No source evidence is linked to this variant.");
            foreach (string id in v.SourceIds)
            {
                if (!ws.Sources.TryGetValue(id, out CatalogueSource? s))
                {
                    if (ws.Sources.Count > 0 || ws.Format.StartsWith("master", StringComparison.Ordinal))
                        a.Warnings.Add($"Linked source '{id}' is not present in sources.json.");
                    else
                        a.Warnings.Add($"Linked source '{id}' cannot be resolved: this dataset has no source register.");
                }
                else if (!string.IsNullOrWhiteSpace(s.EvidenceRole) &&
                         !s.EvidenceRole.Equals("evidence", StringComparison.OrdinalIgnoreCase))
                    a.Warnings.Add($"Linked source '{id}' has role '{s.EvidenceRole}', not evidence.");
            }

            // λ evidence quality: variant provenance first, then the parent property.
            (string lambdaStatus, string lambdaEvidence) = Provenance(product, v, "thermal_conductivity_W_mK");
            a.LambdaEvidenceStatus = lambdaStatus;
            if (IsPositiveFinite(v.ThermalConductivityWmK) && !IsDeclaredStatus(lambdaStatus, allowApproximate: false))
                a.Blocked.Add($"Thermal conductivity evidence status is '{lambdaStatus}', not a declared value.");

            if (v.DataStatus.Equals("PRELIMINARY", StringComparison.OrdinalIgnoreCase))
                a.Blocked.Add("Variant record is PRELIMINARY in the catalogue.");

            string revitName = $"{product.Name} - {v.Id}";
            if (revitName.IndexOfAny(RevitForbidden) >= 0)
                a.Blocked.Add("Product or variant name contains characters Revit does not allow in a material name.");
            a.RevitMaterialName = revitName;

            (string _, string thicknessEvidence) = Provenance(product, v, "thickness_mm");
            if (IsPositiveFinite(v.ThicknessMm))
                a.Traceability.Add($"thickness_mm: {Fmt(v.ThicknessMm)} mm; evidence: {Fallback(thicknessEvidence, v.SourceIds)}");
            if (IsPositiveFinite(v.ThermalConductivityWmK))
                a.Traceability.Add($"thermal_conductivity_W_mK: {Fmt(v.ThermalConductivityWmK)} W/(m·K); evidence: {Fallback(lambdaEvidence, v.SourceIds)}");

            a.Readiness = a.Incomplete.Count > 0 ? VariantReadiness.Incomplete
                : a.Blocked.Count > 0 ? VariantReadiness.Blocked
                : VariantReadiness.Eligible;

            if (a.Readiness == VariantReadiness.Eligible)
            {
                CatalogueSource? first = v.SourceIds.Select(id => ws.Sources.GetValueOrDefault(id)).FirstOrDefault(s => s != null);
                CatalogueProperty? fire = product.Properties.FirstOrDefault(x => x.Name == "reaction_to_fire" && x.Usable);
                double? compressive = v.Number("compressive_strength_kPa") ?? product.Number("compressive_strength_kPa");
                a.ImportProduct = new Product
                {
                    ProductId = v.Id,
                    ParentProductId = product.Id,
                    VariantId = v.Id,
                    Sku = v.ProductCode,
                    Manufacturer = product.Manufacturer,
                    ProductName = revitName,
                    Category = product.Category,
                    MaterialFamily = product.MaterialFamily,
                    ThicknessMm = v.ThicknessMm!.Value,
                    ThermalConductivityWmK = v.ThermalConductivityWmK,
                    CompressiveStrengthKPa = compressive ?? 0,
                    ReactionToFire = fire?.Value ?? "",
                    // Automatic variant verification: dataset readiness, not an independent audit.
                    VerificationStatus = "verified",
                    RevitMaterialName = revitName,
                    SourceUrl = first?.Url ?? "",
                    SourceDocument =
                        $"{(first == null ? "" : first.Document + " | ")}evidence: {string.Join(", ", v.SourceIds)} | " +
                        $"catalogue {ws.DatasetVersion} | published data_status: {Fallback(v.DataStatus, "not supplied")} | " +
                        "SpecSynth automatic variant verification (dataset readiness, not an independent manufacturer audit)" +
                        (a.Warnings.Count == 0 ? "" : " | WARNING: " + string.Join(" ", a.Warnings)),
                    AvailableThicknessesMm = product.Variants.Where(x => IsPositiveFinite(x.ThicknessMm)).Select(x => x.ThicknessMm!.Value).ToList()
                };

                // The existing Revit importer stays the final authority.
                MaterialImportValidationResult final = RevitMaterialCreationService.ValidateProduct(a.ImportProduct);
                if (!final.IsValid)
                {
                    a.Blocked.AddRange(final.Errors.Select(e => "Revit importer validation: " + e));
                    a.Readiness = VariantReadiness.Blocked;
                    a.ImportProduct = null;
                }
            }
            return a;
        }

        private static (string status, string evidence) Provenance(CatalogueProduct p, CatalogueVariant v, string field)
        {
            if (v.Raw["property_provenance"] is JsonObject prov && prov[field] is JsonObject entry)
                return (Str(entry, "status") ?? "", Str(entry, "evidence_id") ?? string.Join(", ", Strings(entry["evidence_ids"])));
            CatalogueProperty? parent = p.Properties.FirstOrDefault(x => x.Name == field);
            if (parent != null) return (parent.Status, parent.EvidenceId);
            return ("", "");
        }

        /// <summary>A declared value: not typical / approximate / range-only / not-stated / not-extracted.</summary>
        private static bool IsDeclaredStatus(string? status, bool allowApproximate)
        {
            if (string.IsNullOrWhiteSpace(status)) return true;
            string s = status.Trim().ToLowerInvariant();
            if (s.StartsWith("not_") || s.Contains("range_only") || s.StartsWith("range")) return false;
            if (!allowApproximate && (s.Contains("typical") || s.Contains("approx") || s.Contains("range"))) return false;
            return true;
        }

        // ------------------------------------------------------------------ exports

        public static void ExportQualityReport(CatalogueWorkspace ws, string path)
        {
            var sb = new StringBuilder();
            Csv(sb, "dataset", "version", "product_id", "product_name", "manufacturer", "category", "data_status",
                "variants", "import_ready_variants", "incomplete_variants", "blocked_variants",
                "properties_declared", "properties_not_usable", "not_usable_property_names", "qa_flags", "source_ids", "data_status_basis");
            foreach (CatalogueProduct p in ws.Products)
                Csv(sb, ws.DatasetName, ws.DatasetVersion, p.Id, p.Name, p.Manufacturer, p.Category, p.DataStatus,
                    p.Variants.Count.ToString(CultureInfo.InvariantCulture),
                    p.EligibleCount.ToString(CultureInfo.InvariantCulture),
                    p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Incomplete).ToString(CultureInfo.InvariantCulture),
                    p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Blocked).ToString(CultureInfo.InvariantCulture),
                    p.Properties.Count(x => x.Usable).ToString(CultureInfo.InvariantCulture),
                    p.Properties.Count(x => !x.Usable).ToString(CultureInfo.InvariantCulture),
                    string.Join("; ", p.Properties.Where(x => !x.Usable).Select(x => $"{x.Name} ({x.Status})")),
                    string.Join("; ", p.QaFlags), string.Join("; ", p.SourceIds), p.DataStatusBasis);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        public static void ExportSkuReadiness(CatalogueWorkspace ws, string path)
        {
            var sb = new StringBuilder();
            Csv(sb, "variant_id", "product_id", "product_name", "manufacturer", "category", "thickness_mm",
                "thermal_conductivity_W_mK", "declared_thermal_resistance_m2K_W", "published_data_status",
                "lambda_evidence_status", "readiness", "reasons", "revit_material_name", "source_ids", "manufacturer_sku");
            foreach (CatalogueProduct p in ws.Products)
                foreach (CatalogueVariant v in p.Variants)
                    Csv(sb, v.Id, p.Id, p.Name, p.Manufacturer, p.Category, Fmt(v.ThicknessMm), Fmt(v.ThermalConductivityWmK),
                        Fmt(v.DeclaredResistanceM2KW), v.DataStatus, v.Assessment.LambdaEvidenceStatus,
                        v.Assessment.Readiness.ToString().ToUpperInvariant(),
                        string.Join("; ", v.Assessment.Incomplete.Concat(v.Assessment.Blocked).Concat(v.Assessment.Warnings.Select(w => "WARNING: " + w))),
                        v.Assessment.Readiness == VariantReadiness.Eligible ? v.Assessment.RevitMaterialName : "",
                        string.Join("; ", v.SourceIds), v.ProductCode);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static void Csv(StringBuilder sb, params string?[] cells) =>
            sb.AppendLine(string.Join(",", cells.Select(c =>
            {
                string t = c ?? "";
                return t.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + t.Replace("\"", "\"\"") + "\"" : t;
            })));

        // ------------------------------------------------------------------ helpers

        internal static string Fmt(double? d) => d.HasValue ? d.Value.ToString("0.####", CultureInfo.InvariantCulture) : "";
        private static string Fallback(string? s, IEnumerable<string> ids) => string.IsNullOrWhiteSpace(s) ? string.Join(", ", ids) : s!;
        private static string Fallback(string? s, string other) => string.IsNullOrWhiteSpace(s) ? other : s!;
        internal static bool IsPositiveFinite(double? v) => v.HasValue && v.Value > 0 && double.IsFinite(v.Value);

        internal static string? Str(JsonObject? obj, string key)
        {
            JsonNode? node = obj?[key];
            if (node == null) return null;
            if (node is JsonValue v && v.TryGetValue(out string? s)) return string.IsNullOrWhiteSpace(s) ? null : s;
            return node.ToJsonString();
        }

        internal static double? Num(JsonObject? obj, string key)
        {
            JsonNode? node = obj?[key];
            if (node is not JsonValue v) return null;
            if (v.TryGetValue(out double d)) return double.IsFinite(d) ? d : null;
            return v.TryGetValue(out string? s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && double.IsFinite(d) ? d : null;
        }

        internal static List<string> Strings(JsonNode? node) =>
            node is JsonArray a
                ? a.Select(n => n is JsonValue v && v.TryGetValue(out string? s) ? s : n?.ToJsonString())
                    .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!).ToList()
                : new List<string>();
    }

    // ====================================================================== models

    public enum VariantReadiness { Eligible, Incomplete, Blocked }

    public sealed class CatalogueWorkspace
    {
        public string DatasetName { get; set; } = "";
        public string DatasetVersion { get; set; } = "";
        public string ReleaseStatus { get; set; } = "";
        public string NullPolicy { get; set; } = "";
        public string SourcePath { get; set; } = "";
        public string Format { get; set; } = "";
        public List<CatalogueProduct> Products { get; } = new();
        public Dictionary<string, CatalogueSource> Sources { get; } = new(StringComparer.Ordinal);
        public List<string> NumericProperties { get; set; } = new();
        public List<string> FilterProperties { get; set; } = new();

        public int VariantCount => Products.Sum(p => p.Variants.Count);
        public int ManufacturerCount => Products.Select(p => p.Manufacturer).Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        public int EligibleVariants => Products.Sum(p => p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Eligible));
        public int IncompleteVariants => Products.Sum(p => p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Incomplete));
        public int BlockedVariants => Products.Sum(p => p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Blocked));
        public int StandaloneEligible => Products.Count(p => p.StandaloneImport != null);
    }

    public sealed class CatalogueProduct
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public string Category { get; set; } = "";
        public string MaterialFamily { get; set; } = "";
        public string DataStatus { get; set; } = "";
        public string DataStatusBasis { get; set; } = "";
        public string RecordStatus { get; set; } = "";
        public string RecordOrigin { get; set; } = "";
        public string DatasetVersionAdded { get; set; } = "";
        public string ProvenanceChannel { get; set; } = "";
        public string Market { get; set; } = "";
        public string MaterialGroup { get; set; } = "";
        public string Notes { get; set; } = "";
        public string RevitMaterialName { get; set; } = "";
        public List<string> QaFlags { get; set; } = new();
        public List<string> Applications { get; set; } = new();
        public List<string> SourceIds { get; set; } = new();
        public List<CatalogueProperty> Properties { get; } = new();
        public List<CatalogueVariant> Variants { get; } = new();
        public JsonObject? Environmental { get; set; }
        public JsonObject Raw { get; set; } = new();

        /// <summary>Fallback datasets only: a complete standalone record the library already accepts.</summary>
        public Product? StandaloneImport { get; set; }
        public List<string> StandaloneDiagnostics { get; set; } = new();

        public int EligibleCount => Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Eligible);
        public bool IsImportReady => EligibleCount > 0 || StandaloneImport != null;

        public double? Number(string name) =>
            Properties.FirstOrDefault(p => p.Name == name && p.Usable && p.Number.HasValue)?.Number;

        /// <summary>Sort key: parent value, else the lowest value over the variants.</summary>
        public double? SortValue(string name)
        {
            double? own = Number(name);
            if (own.HasValue) return own;
            var values = Variants.Select(v => v.Number(name)).Where(x => x.HasValue).Select(x => x!.Value).ToList();
            return values.Count > 0 ? values.Min() : null;
        }

        public bool HasProperty(string name) =>
            Properties.Any(p => p.Name == name && p.Usable) || Variants.Any(v => v.Number(name).HasValue);

        public string Subtitle => string.IsNullOrWhiteSpace(Manufacturer) ? Category : Manufacturer;
    }

    public sealed class CatalogueProperty
    {
        public string Name { get; set; } = "";
        public string Group { get; set; } = "";
        public string Value { get; set; } = "";
        public double? Number { get; set; }
        public string Unit { get; set; } = "";
        public string Status { get; set; } = "";
        public string EvidenceId { get; set; } = "";
        public string Conditions { get; set; } = "";
        public bool Usable { get; set; }
        public string UsableLabel => Usable ? "declared" : "not usable";
    }

    public sealed class CatalogueVariant
    {
        public string Id { get; set; } = "";
        public string ProductId { get; set; } = "";
        public string Name { get; set; } = "";
        public double? ThicknessMm { get; set; }
        public double? ThermalConductivityWmK { get; set; }
        public double? DeclaredResistanceM2KW { get; set; }
        public string RStatus { get; set; } = "";
        public string ProductCode { get; set; } = "";
        public string VariantSourceStatus { get; set; } = "";
        public string DataStatus { get; set; } = "";
        public string Notes { get; set; } = "";
        public List<string> SourceIds { get; set; } = new();
        public List<string> QaFlags { get; set; } = new();
        public JsonObject Raw { get; set; } = new();
        public VariantAssessment Assessment { get; set; } = new();

        public double? Number(string field) => field switch
        {
            "thickness_mm" => ThicknessMm,
            "thermal_conductivity_W_mK" => ThermalConductivityWmK,
            "thermal_resistance_m2K_W" => DeclaredResistanceM2KW,
            _ => ProductCatalogueWorkspace.Num(Raw, field)
        };

        public string Display =>
            (ThicknessMm.HasValue ? $"{ProductCatalogueWorkspace.Fmt(ThicknessMm)} mm" : "thickness not supplied") + " — " + Id;

        // The themed ComboBox shows the selection box via ToString().
        public override string ToString() => Display;

        public string ThicknessText => ProductCatalogueWorkspace.Fmt(ThicknessMm);
        public string LambdaText => ProductCatalogueWorkspace.Fmt(ThermalConductivityWmK);
        public string ResistanceText => ProductCatalogueWorkspace.Fmt(DeclaredResistanceM2KW);
        public string ReadinessText => Assessment.Readiness.ToString().ToUpperInvariant();
        public string ReasonText => string.Join("; ", Assessment.Incomplete.Concat(Assessment.Blocked));
        public string SourceText => string.Join(", ", SourceIds);
    }

    public sealed class VariantAssessment
    {
        public VariantReadiness Readiness { get; set; } = VariantReadiness.Incomplete;
        public List<string> Incomplete { get; } = new();
        public List<string> Blocked { get; } = new();
        /// <summary>Source problems: shown and written into the material, but they do not block the import.</summary>
        public List<string> Warnings { get; } = new();
        public List<string> Traceability { get; } = new();
        public string LambdaEvidenceStatus { get; set; } = "";
        public string RevitMaterialName { get; set; } = "";
        public Product? ImportProduct { get; set; }
    }

    public sealed class CatalogueSource
    {
        public string Id { get; set; } = "";
        public string Publisher { get; set; } = "";
        public string Document { get; set; } = "";
        public string Url { get; set; } = "";
        public string SourceType { get; set; } = "";
        public string EvidenceRole { get; set; } = "";
        public string Accessed { get; set; } = "";
        public List<string> Supports { get; set; } = new();
        public JsonObject Raw { get; set; } = new();
    }
}
