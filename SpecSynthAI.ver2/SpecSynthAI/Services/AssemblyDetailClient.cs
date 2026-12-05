using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    /// <summary>One layer of a catalogue assembly (backend /api/assemblies/{id}, table assembly_layers).</summary>
    public sealed class AssemblyLayer
    {
        public int Index { get; init; }
        public string Role { get; init; } = "";
        public string Material { get; init; } = "";
        public string Product { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public double? ThicknessMm { get; init; }
        public double? LambdaWmK { get; init; }
        public double? RM2KW { get; init; }
        /// <summary>Where λ / R come from, e.g. "not_available", "declared", "calculated".</summary>
        public string ValueBasis { get; init; } = "";
    }

    /// <summary>Catalogue assembly with its layers and source document (SpecSynth Production Catalogue v3.0).</summary>
    public sealed class AssemblyDetail
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Class { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public string SystemReference { get; init; } = "";
        public string Application { get; init; } = "";
        public double? TotalThicknessMm { get; init; }
        public string DataStatus { get; init; } = "";
        public string SourceName { get; init; } = "";
        public string SourceTitle { get; init; } = "";
        public string SourceUrl { get; init; } = "";
        public string Notes { get; init; } = "";
        public string Framing { get; init; } = "";
        public List<AssemblyLayer> Layers { get; } = new();
        public bool HasSource => !string.IsNullOrWhiteSpace(SourceUrl);
    }

    /// <summary>A catalogue cluster (backend /api/clusters): medians of the assemblies in the group.</summary>
    public sealed class CatalogueCluster
    {
        public int Id { get; init; }
        public string Label { get; init; } = "";
        public string Description { get; init; } = "";
        public int Count { get; init; }
        public double? MedianThicknessMm { get; init; }
        public double? MedianU { get; init; }
    }

    /// <summary>One catalogue assembly on the team's 2-D PCA map (assembly_clusters.sqlite).</summary>
    public readonly record struct ClusterPoint(string Id, int ClusterId, double Pca1, double Pca2);

    /// <summary>All catalogue assemblies on the PCA map + the cluster profiles (ver2 backend /api/cluster-map).</summary>
    public sealed class ClusterMapData
    {
        public List<ClusterPoint> Points { get; } = new();
        public List<CatalogueCluster> Clusters { get; } = new();
        public string Method { get; init; } = "";

        /// <summary>v3.1 only: walls that have a group but no map position (no U-value), id → group id.</summary>
        public Dictionary<string, int> Unplaced { get; } = new();

        /// <summary>Axis name drawn on the map ("PCA", "UMAP", "t-SNE").</summary>
        public string Axis { get; init; } = "PCA";

        /// <summary>Extra 2-D views from the team's assembly_projections table ("umap", "tsne"), same order as Points.</summary>
        public Dictionary<string, List<(double X, double Y)?>> Views { get; } = new();
        public string ViewsMethod { get; init; } = "";

        public bool HasView(string key) => Views.TryGetValue(key, out var v) && v.Count == Points.Count && v.Any(p => p.HasValue);

        /// <summary>The same walls and clusters placed by another view (walls without a value are left out). "pca" returns this map.</summary>
        public ClusterMapData WithView(string key)
        {
            if (!HasView(key)) return this;
            var map = new ClusterMapData { Method = ViewsMethod, Axis = key == "tsne" ? "t-SNE" : key.ToUpperInvariant(), ViewsMethod = ViewsMethod };
            List<(double X, double Y)?> v = Views[key];
            for (int i = 0; i < Points.Count; i++)
                if (v[i] is { } xy) map.Points.Add(Points[i] with { Pca1 = xy.X, Pca2 = xy.Y });
            map.Clusters.AddRange(Clusters);
            return map;
        }
    }

    /// <summary>ver2 reader for the team backend's assembly detail and cluster endpoints (+ ver2 /api/cluster-map).</summary>
    public static class AssemblyDetailClient
    {
        private static readonly HttpClient Http = new()
        {
            BaseAddress = new Uri("http://127.0.0.1:8000"), Timeout = TimeSpan.FromSeconds(20)
        };

        private static readonly ConcurrentDictionary<string, AssemblyDetail> Cache = new();
        private static List<CatalogueCluster>? _clusters;

        public static async Task<AssemblyDetail?> GetAsync(string assemblyId)
        {
            if (string.IsNullOrWhiteSpace(assemblyId)) return null;
            if (Cache.TryGetValue(assemblyId, out AssemblyDetail? hit)) return hit;
            try
            {
                using HttpResponseMessage res = await Http.GetAsync($"/api/assemblies/{Uri.EscapeDataString(assemblyId)}");
                if (!res.IsSuccessStatusCode) return null;
                AssemblyDetail? d = Parse(await res.Content.ReadAsStringAsync());
                if (d != null) Cache[assemblyId] = d;
                return d;
            }
            catch
            {
                return null;
            }
        }

        public static AssemblyDetail? Parse(string json)
        {
            if (JsonNode.Parse(json) is not JsonObject o) return null;
            var d = new AssemblyDetail
            {
                Id = Str(o, "assembly_id"),
                Name = Str(o, "assembly_name"),
                Class = Str(o, "assembly_class"),
                Manufacturer = Str(o, "manufacturer_name"),
                SystemReference = Str(o, "system_reference"),
                Application = Str(o, "application"),
                TotalThicknessMm = Num(o, "total_thickness_mm"),
                DataStatus = Str(o, "data_status"),
                SourceName = Str(o, "source_name"),
                SourceTitle = Str(o, "document_title"),
                SourceUrl = Str(o, "source_url"),
                Notes = Str(o, "notes"),
                Framing = Str(o, "framing")
            };
            if (o["layers"] is JsonArray layers)
            {
                foreach (JsonNode? n in layers)
                {
                    if (n is not JsonObject l) continue;
                    d.Layers.Add(new AssemblyLayer
                    {
                        Index = (int)(Num(l, "layer_index") ?? 0),
                        Role = Str(l, "layer_role"),
                        Material = Str(l, "material_description"),
                        Product = Str(l, "product_name"),
                        Manufacturer = Str(l, "layer_manufacturer"),
                        ThicknessMm = Num(l, "thickness_mm"),
                        LambdaWmK = Num(l, "lambda_W_mK"),
                        RM2KW = Num(l, "R_m2K_W"),
                        ValueBasis = Str(l, "value_basis")
                    });
                }
            }
            d.Layers.Sort((a, b) => a.Index.CompareTo(b.Index));
            return d;
        }

        public static async Task<List<CatalogueCluster>> GetClustersAsync()
        {
            if (_clusters != null) return _clusters;
            var list = new List<CatalogueCluster>();
            try
            {
                using HttpResponseMessage res = await Http.GetAsync("/api/clusters");
                if (!res.IsSuccessStatusCode) return list;
                if (JsonNode.Parse(await res.Content.ReadAsStringAsync()) is JsonObject root && root["clusters"] is JsonArray arr)
                {
                    foreach (JsonNode? n in arr)
                    {
                        if (n is not JsonObject c) continue;
                        list.Add(new CatalogueCluster
                        {
                            Id = (int)(Num(c, "cluster_id") ?? -1),
                            Label = Str(c, "cluster_label"),
                            Description = Str(c, "cluster_description"),
                            Count = (int)(Num(c, "count") ?? 0),
                            MedianThicknessMm = Num(c, "median_thickness_mm"),
                            MedianU = Num(c, "median_u_value_W_m2K")
                        });
                    }
                }
                _clusters = list;
            }
            catch
            {
                // offline: the map shows "not available"
            }
            return list;
        }

        private static ClusterMapData? _map;

        /// <summary>Every catalogue wall with its PCA 1 / PCA 2 and K-Means cluster. Null when the backend is offline or older.</summary>
        public static async Task<ClusterMapData?> GetClusterMapAsync()
        {
            if (_map != null) return _map;
            _map = await ReadClusterMapAsync("/api/cluster-map");
            return _map;
        }

        private static ClusterMapData? _mapV31;

        /// <summary>
        /// Two-track clustering v3.1 (ver2 backend /api/cluster-map-v31, same shape): real-wall library groups and
        /// computed-wall clusters (PRELIMINARY). Null when the backend is offline or older than ver2-constraints-7.
        /// </summary>
        public static async Task<ClusterMapData?> GetClusterMapV31Async()
        {
            if (_mapV31 != null) return _mapV31;
            _mapV31 = await ReadClusterMapAsync("/api/cluster-map-v31");
            return _mapV31;
        }

        private static async Task<ClusterMapData?> ReadClusterMapAsync(string path)
        {
            try
            {
                using HttpResponseMessage res = await Http.GetAsync(path);
                if (!res.IsSuccessStatusCode) return null;
                if (JsonNode.Parse(await res.Content.ReadAsStringAsync()) is not JsonObject root) return null;
                var data = new ClusterMapData { Method = Str(root, "method"), ViewsMethod = Str(root, "views_method") };
                // v3.1 only: walls without a map position (no U-value) and their group.
                if (root["unplaced"] is JsonArray up)
                    foreach (JsonNode? n in up)
                        if (n is JsonArray u && u.Count >= 2)
                            data.Unplaced[u[0]!.GetValue<string>()] = u[1]!.GetValue<int>();
                if (root["points"] is JsonArray pts)
                    foreach (JsonNode? n in pts)
                        if (n is JsonArray a && a.Count >= 4)
                            data.Points.Add(new ClusterPoint(a[0]!.GetValue<string>(), a[1]!.GetValue<int>(),
                                a[2]!.GetValue<double>(), a[3]!.GetValue<double>()));
                if (root["clusters"] is JsonArray cl)
                    foreach (JsonNode? n in cl)
                        if (n is JsonObject c)
                            data.Clusters.Add(new CatalogueCluster
                            {
                                Id = (int)(Num(c, "cluster_id") ?? -1), Label = Str(c, "cluster_label"),
                                Count = (int)(Num(c, "count") ?? 0), MedianThicknessMm = Num(c, "median_thickness_mm"),
                                MedianU = Num(c, "median_u_value_W_m2K")
                            });
                // Optional extra views (newer backend only); an older backend simply has none.
                // A broken view never costs the PCA map: it is just dropped.
                try
                {
                    if (root["views"] is JsonObject views)
                        foreach (var (key, node) in views)
                            if (node is JsonArray arr)
                            {
                                var list = new List<(double X, double Y)?>(arr.Count);
                                foreach (JsonNode? n in arr)
                                    list.Add(n is JsonArray xy && xy.Count >= 2 && xy[0] != null && xy[1] != null
                                        ? (xy[0]!.GetValue<double>(), xy[1]!.GetValue<double>()) : null);
                                data.Views[key] = list;
                            }
                }
                catch { data.Views.Clear(); }
                return data.Points.Count > 0 ? data : null;
            }
            catch
            {
                return null;
            }
        }

        private static string Str(JsonObject o, string key)
        {
            JsonNode? n = o[key];
            if (n == null) return "";
            try { return n.GetValue<string>() ?? ""; }
            catch { return n.ToJsonString().Trim('"'); }
        }

        private static double? Num(JsonObject o, string key)
        {
            JsonNode? n = o[key];
            if (n == null) return null;
            try { return n.GetValue<double>(); }
            catch
            {
                return double.TryParse(n.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
            }
        }
    }
}
