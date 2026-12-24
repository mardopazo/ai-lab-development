using System.Text.Json;
using System.Text.Json.Serialization;
using CatalogSearch.Catalog;

namespace CatalogSearch.Chat;

/// <summary>Runs the tools the model can call. A bad call returns an error the model can correct.</summary>
public sealed class CatalogTools(IProductCatalog catalog)
{
    public const string SearchProducts = "search_products";
    public const string CheckStock = "check_stock";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // A misspelled filter must fail: ignoring it would return products the user did not ask for.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Runs a call. Products are the ones the result mentions.</summary>
    public (ToolResult Result, IReadOnlyList<Product> Products) Execute(ToolCall call)
    {
        try
        {
            return call.Name switch
            {
                SearchProducts => Search(call),
                CheckStock => Check(call),
                _ => Error(call, $"Unknown tool '{call.Name}'."),
            };
        }
        catch (JsonException ex)
        {
            return Error(call, $"Invalid input: {ex.Message}");
        }
        catch (ArgumentException ex)
        {
            return Error(call, ex.Message);
        }
    }

    private (ToolResult, IReadOnlyList<Product>) Search(ToolCall call)
    {
        var input = Read<SearchInput>(call);
        var result = catalog.Search(new SearchCriteria
        {
            Text = input.Text,
            Category = input.Category,
            Color = input.Color,
            Size = input.Size,
            MinPrice = input.MinPrice,
            MaxPrice = input.MaxPrice,
            Waterproof = input.Waterproof,
            InStockOnly = input.InStockOnly ?? false,
        });

        var content = new SearchOutput(result.TotalMatches, [.. result.Products.Select(p => new ProductOutput(
            p.Id, p.Name, p.Category, p.Color, p.Price, p.Waterproof, p.Description,
            p.Stock.ToDictionary(s => s.Size, s => s.Quantity)))]);
        return (Success(call, content), result.Products);
    }

    private (ToolResult, IReadOnlyList<Product>) Check(ToolCall call)
    {
        var input = Read<CheckStockInput>(call);
        if (string.IsNullOrWhiteSpace(input.ProductId) || string.IsNullOrWhiteSpace(input.Size))
        {
            return Error(call, "Both product_id and size are required.");
        }

        var check = catalog.CheckStock(input.ProductId, input.Size);
        var product = catalog.Find(input.ProductId);
        return (Success(call, check), product is null ? [] : [product]);
    }

    private static T Read<T>(ToolCall call) =>
        call.Input.Deserialize<T>(JsonOptions) ?? throw new JsonException("the input is null.");

    private static ToolResult Success<T>(ToolCall call, T content) =>
        new(call.Id, JsonSerializer.Serialize(content, JsonOptions), IsError: false);

    private static (ToolResult, IReadOnlyList<Product>) Error(ToolCall call, string message) =>
        (new ToolResult(call.Id, message, IsError: true), []);
}

public sealed record SearchInput(
    string? Text = null, string? Category = null, string? Color = null, string? Size = null,
    decimal? MinPrice = null, decimal? MaxPrice = null, bool? Waterproof = null, bool? InStockOnly = null);

public sealed record CheckStockInput(string? ProductId = null, string? Size = null);

public sealed record SearchOutput(int TotalMatches, IReadOnlyList<ProductOutput> Products);

/// <summary>A product as the model sees it, with the stock as size and units.</summary>
public sealed record ProductOutput(
    string Id, string Name, string Category, string Color, decimal Price, bool Waterproof, string Description,
    IReadOnlyDictionary<string, int> Stock);
