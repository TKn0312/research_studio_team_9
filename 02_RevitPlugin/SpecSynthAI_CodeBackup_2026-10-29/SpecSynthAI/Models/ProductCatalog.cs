using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpecSynthAI.Models
{
    public class ProductCatalog
    {
        public List<Product> Products { get; set; } = new();

    public static ProductCatalog Load(string filePath)
        {
            string json = File.ReadAllText(filePath);

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
            };

            return JsonSerializer.Deserialize<ProductCatalog>(json, options)
                   ?? new ProductCatalog();
        }
    }

}
