using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Reads the SpecSynth Production Catalogue v3.0 (relational export) and converts each product
    /// into the nested record shape that <see cref="ProductLibraryService"/> already understands.
    ///
    /// Accepted inputs:
    ///  - 02_Catalogue_Data\products.json (sibling tables manufacturers.json, product_variants.json,
    ///    technical_properties.json and material_taxonomy.json are read from the same folder), or
    ///  - SpecSynth_Catalogue_v3.0_relational.json (all tables in one file).
    ///
    /// Rules (AGENTS.md): values are copied, never estimated. A property is used only when its
    /// evidence status is VERIFIED, PARTIALLY_VERIFIED or PRELIMINARY and it is not superseded;
    /// CONFLICTED / SUPERSEDED / REVIEW_REQUIRED values are left out, so the UI shows them as missing
    /// (CANNOT VERIFY). Each chosen value keeps its source_id and verification status.
    /// </summary>
    internal static class CatalogueV3Adapter
    {
        private static readonly string[] UsableStatuses = { "VERIFIED", "PARTIALLY_VERIFIED", "PRELIMINARY" };

        public static bool IsRelationalBundle(JsonObject root) =>
            root["tables"] is JsonObject tables && tables["products"] is JsonArray;

        public static bool IsFlatProductTable(JsonArray records) =>
            records.FirstOrDefault() is JsonObject first &&
            first["manufacturer_id"] != null && first["identification"] == null;

        public sealed class Converted
        {
            public string DatasetName { get; set; } = "";
            public string DatasetVersion { get; set; } = "";
            public List<JsonObject> Products { get; } = new();
        }

        public static Converted FromRelationalBundle(JsonObject root)
        {
            var tables = (JsonObject)root["tables"]!;
            JsonArray Table(string name) => tables[name] as JsonArray ?? new JsonArray();

            var familyToCategory = new Dictionary<string, (string family, string category)>(StringComparer.Ordinal);
            var categoryNames = Table("material_categories").OfType<JsonObject>()
                .Where(c => Str(c, "category_id") != null)
                .ToDictionary(c => Str(c, "category_id")!, c => Str(c, "category_name") ?? "", StringComparer.Ordinal);
            foreach (JsonObject f in Table("material_families").OfType<JsonObject>())
            {
                string? id = Str(f, "material_family_id");
                if (id == null) continue;
                string cat = Str(f, "category_id") is string cid && categoryNames.TryGetValue(cid, out var n) ? n : "";
                familyToCategory[id] = (Str(f, "family_name") ?? id, cat);
            }

            return Build(Table("products"), Table("manufacturers"), Table("product_variants"),
                Table("technical_properties"), familyToCategory,
                Str(root["metadata"] as JsonObject, "title") ?? "SpecSynth Production Catalogue v3.0",
                Str(root["metadata"] as JsonObject, "dataset_version") ?? "3.0.0");
        }

        public static Converted FromProductTableFile(string productsPath, JsonObject root)
        {
            string dir = Path.GetDirectoryName(productsPath) ?? "";
            JsonArray Sibling(string file)
            {
                string p = Path.Combine(dir, file);
                if (!File.Exists(p)) return new JsonArray();
                return (JsonNode.Parse(File.ReadAllText(p)) as JsonObject)?["records"] as JsonArray ?? new JsonArray();
            }

            var familyToCategory = new Dictionary<string, (string family, string category)>(StringComparer.Ordinal);
            foreach (JsonNode? node in Sibling("material_taxonomy.json"))
                WalkTaxonomy(node as JsonObject, "", familyToCategory);

            JsonObject? meta = root["metadata"] as JsonObject;
            return Build((JsonArray)root["records"]!, Sibling("manufacturers.json"), Sibling("product_variants.json"),
                Sibling("technical_properties.json"), familyToCategory,
                "SpecSynth Production Catalogue v3.0", Str(meta, "dataset_version") ?? "3.0.0");
        }

        private static void WalkTaxonomy(JsonObject? node, string categoryName,
            Dictionary<string, (string family, string category)> map)
        {
            if (node == null) return;
            string name = Str(node, "category_name") ?? categoryName;
            if (Str(node, "material_family_id") is string familyId)
                map[familyId] = (Str(node, "family_name") ?? familyId, categoryName);
            foreach (string child in new[] { "subcategories", "families", "children" })
                if (node[child] is JsonArray arr)
                    foreach (JsonNode? c in arr) WalkTaxonomy(c as JsonObject, name, map);
        }

        private static Converted Build(JsonArray products, JsonArray manufacturers, JsonArray variants,
            JsonArray technical, Dictionary<string, (string family, string category)> families,
            string datasetName, string datasetVersion)
        {
            var mfr = manufacturers.OfType<JsonObject>().Where(m => Str(m, "manufacturer_id") != null)
                .GroupBy(m => Str(m, "manufacturer_id")!).ToDictionary(g => g.Key, g => g.First());
            var variantsByProduct = variants.OfType<JsonObject>().Where(v => Str(v, "product_id") != null)
                .GroupBy(v => Str(v, "product_id")!).ToDictionary(g => g.Key, g => g.ToList());
            var propsByProduct = technical.OfType<JsonObject>().Where(p => Str(p, "product_id") != null)
                .GroupBy(p => Str(p, "product_id")!).ToDictionary(g => g.Key, g => g.ToList());

            var result = new Converted { DatasetName = datasetName, DatasetVersion = datasetVersion };

            foreach (JsonObject p in products.OfType<JsonObject>())
            {
                string id = Str(p, "product_id") ?? "";
                var props = propsByProduct.TryGetValue(id, out var lp) ? lp : new List<JsonObject>();
                var productProps = props.Where(x => Str(x, "variant_id") == null).ToList();
                var vars = variantsByProduct.TryGetValue(id, out var lv) ? lv : new List<JsonObject>();
                mfr.TryGetValue(Str(p, "manufacturer_id") ?? "", out JsonObject? manufacturer);
                families.TryGetValue(Str(p, "material_family_id") ?? "", out var fam);

                var thermal = new JsonObject();
                if (Pick(productProps, "thermal_conductivity", "W/(m·K)") is JsonObject lambda)
                    thermal["thermal_conductivity_W_mK"] = Property(lambda, Num(lambda, "numeric_value"));

                var fire = new JsonObject();
                if ((Pick(productProps, "reaction_to_fire", null) ?? Pick(productProps, "euroclass", null)) is JsonObject rtf)
                    fire["reaction_to_fire"] = Property(rtf, Str(rtf, "property_value"));

                var mechanical = new JsonObject();
                if (Pick(productProps, "compressive_strength", "kPa") is JsonObject cs)
                    mechanical["compressive_strength_kPa"] = Property(cs, Num(cs, "numeric_value"));
                else if (Pick(productProps, "compressive_strength", "MPa") is JsonObject csMpa && Num(csMpa, "numeric_value") is double mpa)
                    mechanical["compressive_strength_kPa"] = Property(csMpa, mpa * 1000.0, "converted from MPa (x1000)");

                var physical = new JsonObject();
                if (Pick(productProps, "thickness", "mm") is JsonObject th)
                    physical["thickness_mm"] = Property(th, Num(th, "numeric_value"));

                var variantArray = new JsonArray();
                var thicknesses = new SortedSet<double>();
                foreach (JsonObject v in vars)
                {
                    double? mm = Num(v, "thickness_mm");
                    string? vid = Str(v, "variant_id");
                    var vProps = props.Where(x => Str(x, "variant_id") == vid).ToList();
                    JsonObject? vLambda = Pick(vProps, "thermal_conductivity", "W/(m·K)");
                    var item = new JsonObject
                    {
                        ["variant_id"] = vid,
                        ["variant_name"] = Str(v, "variant_name"),
                        ["thickness_mm"] = mm,
                        ["product_code"] = Str(v, "manufacturer_variant_code"),
                        ["variant_status"] = Str(v, "variant_status"),
                    };
                    if (vLambda != null)
                    {
                        item["thermal_conductivity_W_mK"] = Num(vLambda, "numeric_value");
                        item["thermal_conductivity_source_id"] = Str(vLambda, "source_id");
                        item["thermal_conductivity_status"] = Str(vLambda, "verification_status");
                    }
                    variantArray.Add(item);
                    if (mm is double d && d > 0) thicknesses.Add(d);
                }
                if (thicknesses.Count > 0)
                    physical["available_thicknesses_mm"] = new JsonObject
                    {
                        ["value"] = new JsonArray(thicknesses.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()),
                        ["unit"] = "mm",
                        ["basis"] = "catalogue v3.0 product_variants"
                    };

                var nested = new JsonObject
                {
                    ["identification"] = new JsonObject
                    {
                        ["product_id"] = id,
                        ["product_name"] = Str(p, "product_name"),
                        ["manufacturer"] = Str(manufacturer, "manufacturer_name") ?? Str(p, "manufacturer_id"),
                        ["product_code"] = Str(p, "product_code"),
                        ["market"] = Str(p, "market"),
                    },
                    ["classification"] = new JsonObject
                    {
                        ["category"] = string.IsNullOrWhiteSpace(fam.category) ? fam.family : fam.category,
                        ["material_family"] = fam.family ?? Str(p, "material_family_id"),
                        ["material_family_id"] = Str(p, "material_family_id"),
                    },
                    ["properties"] = new JsonObject
                    {
                        ["physical"] = physical,
                        ["thermal"] = thermal,
                        ["fire"] = fire,
                        ["mechanical"] = mechanical,
                    },
                    ["verification"] = new JsonObject
                    {
                        // Catalogue v3 uses VERIFIED / PARTIALLY_VERIFIED / CONFLICTED.
                        ["record_status"] = Str(p, "data_status")?.ToLowerInvariant(),
                        ["identity_status"] = Str(p, "identity_status"),
                        ["identity_basis"] = Str(p, "identity_basis"),
                    },
                    ["documentation"] = new JsonObject
                    {
                        ["primary_product_url"] = Str(p, "product_url"),
                    },
                    // No Revit material mapping exists in catalogue v3.0; it is left empty on purpose.
                    ["bim_mapping"] = new JsonObject(),
                    ["available_variants"] = variantArray,
                    ["catalogue_v3"] = new JsonObject
                    {
                        ["dataset"] = $"{datasetName} {datasetVersion}",
                        ["product"] = p.DeepClone(),
                        ["manufacturer"] = manufacturer?.DeepClone(),
                        ["product_level_properties"] = new JsonArray(productProps.Select(x => (JsonNode)x.DeepClone()).ToArray()),
                    },
                };
                if (thicknesses.Count > 0 && physical["thickness_mm"] == null)
                    nested["record_type"] = "product_family";

                result.Products.Add(nested);
            }
            return result;
        }

        /// <summary>Best usable evidence record for one property (VERIFIED first), or null.</summary>
        private static JsonObject? Pick(List<JsonObject> props, string name, string? unit) =>
            props.Where(x => Str(x, "property_name") == name)
                 .Where(x => unit == null || Str(x, "unit") == unit)
                 .Where(x => Str(x, "superseded_by") == null)
                 .Where(x => Array.IndexOf(UsableStatuses, Str(x, "verification_status") ?? "") >= 0)
                 .Where(x => unit == null || Num(x, "numeric_value") is double d && d > 0 && !double.IsInfinity(d))
                 .OrderBy(x => Array.IndexOf(UsableStatuses, Str(x, "verification_status")!))
                 .ThenBy(x => Str(x, "property_record_id"), StringComparer.Ordinal)
                 .FirstOrDefault();

        private static JsonObject Property(JsonObject evidence, object? value, string? note = null)
        {
            var o = new JsonObject
            {
                ["value"] = value switch { double d => JsonValue.Create(d), string s => JsonValue.Create(s), _ => null },
                ["unit"] = Str(evidence, "unit"),
                ["source_id"] = Str(evidence, "source_id"),
                ["verification_status"] = Str(evidence, "verification_status"),
                ["evidence_class"] = Str(evidence, "evidence_class"),
                ["property_record_id"] = Str(evidence, "property_record_id"),
            };
            if (note != null) o["note"] = note;
            return o;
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
