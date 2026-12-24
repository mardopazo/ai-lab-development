using System.Text.Json;

namespace CatalogSearch.Catalog;

/// <summary>Reads the catalog JSON file, the source of the data for every provider.</summary>
public static class CatalogFile
{
    public static IReadOnlyList<Product> Load(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<List<Product>>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"The catalog file '{path}' is empty.");
    }
}
