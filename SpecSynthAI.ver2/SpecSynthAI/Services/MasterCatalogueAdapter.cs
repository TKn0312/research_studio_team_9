using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Reads the SpecSynth Unified Master Catalogue (master-1.0) Revit export
    /// (SpecSynth_Master_Database_v1.0\integration\exports\revit_json\products.json, with the sibling
    /// variants.json and sources.json) and converts it into the nested record shape that
    /// <see cref="ProductLibraryService"/> already understands.
    ///
    /// Rules: values are copied, never estimated. Verification status is copied as published
    /// (data_status VERIFIED / PARTIALLY_VERIFIED), never upgraded. Property values whose status says
    /// they are not stated / not extracted / range-only are kept under properties.excluded so the
    /// library reports them as missing (CANNOT VERIFY). The export carries no Revit material mapping,
    /// so bim_mapping is left empty on purpose.
    /// </summary>
    internal static class MasterCatalogueAdapter
    {
        private static readonly Dictionary<string, string> Groups = new(StringComparer.Ordinal)
        {
            ["thermal_conductivity_W_mK"] = "thermal",
            ["thermal_resistance_m2K_W"] = "thermal",
            ["specific_heat_capacity_J_kgK"] = "thermal",
            ["density_kg_m3"] = "physical",
            ["thickness_mm"] = "physical",
            ["surface_mass_kg_m2"] = "physical",
            ["surface_mass_g_m2"] = "physical",
            ["unit_length_mm"] = "physical",
            ["unit_height_mm"] = "physical",
            ["unit_mass_kg"] = "physical",
            ["board_length_mm"] = "physical",
            ["board_width_mm"] = "physical",
            ["reaction_to_fire"] = "fire",
            ["non_combustible_certificate"] = "fire",
            ["charring_rate_wall_mm_min"] = "fire",
            ["compressive_strength_kPa"] = "mechanical",
            ["compressive_strength_MPa"] = "mechanical",
            ["compressive_strength_class"] = "mechanical",
            ["tensile_strength_perpendicular_kPa"] = "mechanical",
            ["tensile_strength_MPa"] = "mechanical",
            ["flexural_strength_kPa"] = "mechanical",
            ["flexural_strength_MPa"] = "mechanical",
            ["characteristic_cylinder_strength_fck_MPa"] = "mechanical",
            ["strength_class"] = "mechanical",
            ["vapour_resistance_factor_mu"] = "moisture",
            ["vapour_resistance_factor_mu_dry"] = "moisture",
            ["vapour_resistance_factor_mu_wet"] = "moisture",
            ["water_vapour_diffusion_factor_mu"] = "moisture",
            ["vapour_diffusion_factor_mu"] = "moisture",
            ["sd_value_m"] = "moisture",
            ["water_absorption_percent"] = "moisture",
            ["water_absorption_long_term_percent"] = "moisture",
            ["water_absorption_short_term_kg_m2"] = "moisture",
            ["moisture_content_percent"] = "moisture",
        };

        /// <summary>True for a master-1.0 export: a flat 'products' array whose records carry
        /// product_id at the top level and no nested 'identification' block.</summary>
        public static bool IsMasterExport(JsonObject root) =>
            root["products"] is JsonArray products &&
            products.FirstOrDefault() is JsonObject first &&
            first["identification"] == null &&
            first["product_id"] is JsonValue &&
            first["product_name"] != null;

        /// <summary>Returns a new root { dataset_metadata, products[] } in the nested record shape.</summary>
        public static JsonObject ToNestedRoot(string productsPath, JsonObject root)
        {
            string dir = Path.GetDirectoryName(productsPath) ?? "";
            JsonArray Sibling(string file, string key)
            {
                string p = Path.Combine(dir, file);
                if (!File.Exists(p)) return new JsonArray();
                return (JsonNode.Parse(File.ReadAllText(p)) as JsonObject)?[key] as JsonArray ?? new JsonArray();
            }

            var variantsByProduct = Sibling("variants.json", "variants").OfType<JsonObject>()
                .Where(v => Str(v, "product_id") != null)
                .GroupBy(v => Str(v, "product_id")!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            var sources = Sibling("sources.json", "sources").OfType<JsonObject>()
                .Where(s => Str(s, "source_id") != null)
                .GroupBy(s => Str(s, "source_id")!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            JsonObject meta = (root["dataset_metadata"] as JsonObject)?.DeepClone() as JsonObject ?? new JsonObject();
            if (Str(meta, "dataset_name") == null) meta["dataset_name"] = "SpecSynth Unified Master Catalogue";

            var products = new JsonArray();
            foreach (JsonObject p in ((JsonArray)root["products"]!).OfType<JsonObject>())
                products.Add(Convert(p, variantsByProduct, sources));

            return new JsonObject { ["dataset_metadata"] = meta, ["products"] = products };
        }

        private static JsonObject Convert(JsonObject p,
            Dictionary<string, List<JsonObject>> variantsByProduct,
            Dictionary<string, JsonObject> sources)
        {
            string id = Str(p, "product_id") ?? "";

            var sections = new Dictionary<string, JsonObject>(StringComparer.Ordinal)
            {
                ["physical"] = new(), ["thermal"] = new(), ["fire"] = new(),
                ["mechanical"] = new(), ["moisture"] = new(), ["other"] = new(), ["excluded"] = new()
            };
            if (p["properties"] is JsonObject props)
            {
                foreach (var (name, node) in props)
                {
                    if (node is not JsonObject prop) continue;
                    JsonObject copy = (JsonObject)prop.DeepClone();
                    if (Str(prop, "evidence_id") is string ev && copy["evidence_ids"] == null)
                        copy["evidence_ids"] = new JsonArray(ev);

                    string group = IsUsable(Str(prop, "status"))
                        ? (Groups.TryGetValue(name, out string? g) ? g : "other")
                        : "excluded";
                    sections[group][name] = copy;

                    // Library reads compressive strength in kPa; convert a declared MPa value (x1000).
                    if (name == "compressive_strength_MPa" && group == "mechanical" &&
                        props["compressive_strength_kPa"] == null && Num(prop, "value") is double mpa)
                    {
                        JsonObject kpa = (JsonObject)copy.DeepClone();
                        kpa["value"] = mpa * 1000.0;
                        kpa["unit"] = "kPa";
                        kpa["note"] = "converted from compressive_strength_MPa (x1000)";
                        sections["mechanical"]["compressive_strength_kPa"] = kpa;
                    }
                }
            }

            var variantArray = new JsonArray();
            var thicknesses = new SortedSet<double>();
            foreach (JsonObject v in variantsByProduct.TryGetValue(id, out var vs) ? vs : new List<JsonObject>())
            {
                double? mm = Num(v, "thickness_mm");
                variantArray.Add(new JsonObject
                {
                    ["variant_id"] = Str(v, "variant_id"),
                    ["variant_name"] = Str(v, "variant_name"),
                    ["thickness_mm"] = mm,
                    ["product_code"] = Str(v, "product_code"),
                    ["thermal_conductivity_W_mK"] = Num(v, "thermal_conductivity_W_mK"),
                    ["declared_thermal_resistance_m2K_W"] = Num(v, "thermal_resistance_m2K_W"),
                    ["r_status"] = Str(v, "r_status"),
                    ["variant_status"] = Str(v, "variant_source_status"),
                    ["data_status"] = Str(v, "data_status"),
                    ["source_ids"] = v["source_ids"]?.DeepClone(),
                    ["notes"] = Str(v, "variant_notes"),
                });
                if (mm is double d && d > 0 && !double.IsInfinity(d)) thicknesses.Add(d);
            }
            if (thicknesses.Count > 0)
                sections["physical"]["available_thicknesses_mm"] = new JsonObject
                {
                    ["value"] = new JsonArray(thicknesses.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()),
                    ["unit"] = "mm",
                    ["basis"] = "master-1.0 variants.json"
                };

            var sourceList = new JsonArray();
            if (p["source_ids"] is JsonArray ids)
                foreach (string? sid in ids.Select(n => n?.ToString()))
                    if (sid != null && sources.TryGetValue(sid, out JsonObject? s)) sourceList.Add(s.DeepClone());
            string? firstUrl = sourceList.OfType<JsonObject>().Select(s => Str(s, "url")).FirstOrDefault(u => u != null);

            var nested = new JsonObject
            {
                ["identification"] = new JsonObject
                {
                    ["product_id"] = id,
                    ["product_name"] = Str(p, "product_name"),
                    ["manufacturer"] = Str(p, "manufacturer"),
                    ["market"] = Str(p, "market"),
                    ["certificate_number"] = Str(p, "certificate_number"),
                    ["trade_names"] = p["trade_names"]?.DeepClone(),
                },
                ["classification"] = new JsonObject
                {
                    ["category"] = Str(p, "category") ?? Str(p, "material_category_label"),
                    ["material_family"] = Str(p, "material_family"),
                    ["material_category_group"] = Str(p, "material_category_group"),
                    ["material_category_label"] = Str(p, "material_category_label"),
                    ["applications"] = p["applications_declared"]?.DeepClone(),
                },
                ["properties"] = new JsonObject(sections
                    .Where(kv => kv.Value.Count > 0)
                    .Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                ["verification"] = new JsonObject
                {
                    // Copied as published: VERIFIED -> "verified", PARTIALLY_VERIFIED -> "partially_verified".
                    ["record_status"] = Str(p, "data_status")?.ToLowerInvariant(),
                    ["data_status_basis"] = Str(p, "data_status_basis"),
                    ["master_record_status"] = Str(p, "record_status"),
                    ["qa_flags"] = p["qa_flags"]?.DeepClone(),
                },
                ["documentation"] = new JsonObject
                {
                    ["primary_product_url"] = firstUrl,
                    ["sources"] = sourceList,
                },
                // master-1.0 carries no Revit material mapping; left empty on purpose.
                ["bim_mapping"] = new JsonObject(),
                ["environmental"] = p["environmental"]?.DeepClone(),
                ["available_variants"] = variantArray,
                ["master_catalogue"] = p.DeepClone(),
            };
            if (thicknesses.Count > 0 && sections["physical"]["thickness_mm"] == null)
                nested["record_type"] = "product_family";
            return nested;
        }

        private static bool IsUsable(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return true;
            string s = status.Trim().ToLowerInvariant();
            return !(s.StartsWith("not_") || s.StartsWith("range_only"));
        }

        private static string? Str(JsonObject? obj, string key)
        {
            JsonNode? node = obj?[key];
            if (node == null) return null;
            if (node is JsonValue v && v.TryGetValue<string>(out string? s)) return string.IsNullOrWhiteSpace(s) ? null : s;
            return node.ToString();
        }

        private static double? Num(JsonObject? obj, string key)
        {
            JsonNode? node = obj?[key];
            if (node == null) return null;
            if (node is JsonValue v && v.TryGetValue<double>(out double d)) return d;
            return double.TryParse(node.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : null;
        }
    }
}
