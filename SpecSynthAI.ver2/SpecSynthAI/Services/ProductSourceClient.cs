using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    /// <summary>One source document of a catalogue product (production catalogue table sources).</summary>
    public sealed class ProductSourceDoc
    {
        public string Id { get; init; } = "";
        public string Type { get; init; } = "";
        public string Url { get; init; } = "";
        public string Title { get; init; } = "";
        public string IssuedBy { get; init; } = "";
        public int PropertiesCited { get; init; }
    }

    public sealed class ProductSource
    {
        public string ProductId { get; init; } = "";
        public string ProductName { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public string DataStatus { get; init; } = "";
        public List<ProductSourceDoc> Sources { get; } = new();
    }

    /// <summary>
    /// 2026-12-13 (user: "for the list [Best options], when clicking, show the pdf catalogue information"): the
    /// manufacturer documents of one catalogue product (backend /api/product-source/{id}, product_source_ver2.py).
    /// Read-only; null when the backend is off, older, or the product is unknown.
    /// </summary>
    public static class ProductSourceClient
    {
        private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://127.0.0.1:8000"), Timeout = TimeSpan.FromSeconds(15) };
        private static readonly ConcurrentDictionary<string, ProductSource> Cache = new();

        public static ProductSource? Cached(string productId) => Cache.TryGetValue(productId, out ProductSource? p) ? p : null;

        public static async Task<ProductSource?> GetAsync(string productId)
        {
            if (string.IsNullOrWhiteSpace(productId)) return null;
            if (Cache.TryGetValue(productId, out ProductSource? hit)) return hit;
            try
            {
                using HttpResponseMessage res = await Http.GetAsync($"/api/product-source/{Uri.EscapeDataString(productId)}");
                if (!res.IsSuccessStatusCode) return null;
                if (JsonNode.Parse(await res.Content.ReadAsStringAsync()) is not JsonObject o) return null;
                var p = new ProductSource
                {
                    ProductId = S(o, "product_id"), ProductName = S(o, "product_name"), Manufacturer = S(o, "manufacturer"), DataStatus = S(o, "data_status")
                };
                if (o["sources"] is JsonArray a)
                    foreach (JsonNode? n in a)
                        if (n is JsonObject s)
                            p.Sources.Add(new ProductSourceDoc
                            {
                                Id = S(s, "source_id"), Type = S(s, "source_type"), Url = S(s, "source_url"), Title = S(s, "document_title"),
                                IssuedBy = S(s, "issued_by"), PropertiesCited = s["properties_cited"] is JsonValue v && v.TryGetValue(out int k) ? k : 0
                            });
                Cache[productId] = p;
                return p;
            }
            catch
            {
                return null;
            }
        }

        private static string S(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out string? s) ? s ?? "" : "";
    }
}
