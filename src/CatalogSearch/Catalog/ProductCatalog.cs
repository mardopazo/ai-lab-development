using System.Text.Json;

namespace CatalogSearch.Catalog;

/// <summary>Catalog held in memory, loaded once from a JSON file.</summary>
public sealed class ProductCatalog : IProductCatalog
{
    private readonly IReadOnlyList<Product> _products;
    private readonly Dictionary<string, Product> _byId;

    public ProductCatalog(IEnumerable<Product> products)
    {
        // Cheapest first; the ID breaks ties so results are always in the same order.
        _products = [.. products.OrderBy(p => p.Price).ThenBy(p => p.Id, StringComparer.Ordinal)];
        _byId = _products.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        Categories = DistinctSorted(p => p.Category);
        Colors = DistinctSorted(p => p.Color);
    }

    public IReadOnlyList<string> Categories { get; }

    public IReadOnlyList<string> Colors { get; }

    public static ProductCatalog FromJsonFile(string path)
    {
        using var stream = File.OpenRead(path);
        var products = JsonSerializer.Deserialize<List<Product>>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"The catalog file '{path}' is empty.");
        return new ProductCatalog(products);
    }

    public SearchResult Search(SearchCriteria criteria)
    {
        Validate(criteria);

        var words = SplitWords(criteria.Text ?? string.Empty);
        var matches = _products.Where(p => Matches(p, criteria, words)).ToList();
        return new SearchResult(matches.Count, matches.Take(criteria.Limit).ToList());
    }

    public StockCheck CheckStock(string productId, string size)
    {
        if (!_byId.TryGetValue(productId, out var product))
        {
            return new StockCheck(productId, size, StockStatus.UnknownProduct, 0);
        }

        var stock = product.Stock.FirstOrDefault(s => Same(s.Size, size));
        if (stock is null)
        {
            return new StockCheck(product.Id, size, StockStatus.UnknownSize, 0);
        }

        var status = stock.Quantity > 0 ? StockStatus.InStock : StockStatus.OutOfStock;
        return new StockCheck(product.Id, stock.Size, status, stock.Quantity);
    }

    private static bool Matches(Product p, SearchCriteria c, string[] words) =>
        (IsUnset(c.Category) || Same(p.Category, c.Category))
        && (IsUnset(c.Color) || Same(p.Color, c.Color))
        && (c.MinPrice is null || p.Price >= c.MinPrice)
        && (c.MaxPrice is null || p.Price <= c.MaxPrice)
        && (c.Waterproof is null || p.Waterproof == c.Waterproof)
        && MatchesStock(p, c)
        && words.All(w => ContainsWord(p, w));

    // Size and stock are checked on the same entry: units left in another size do not count.
    private static bool MatchesStock(Product p, SearchCriteria c) =>
        p.Stock.Any(s => (IsUnset(c.Size) || Same(s.Size, c.Size)) && (!c.InStockOnly || s.Quantity > 0));

    // Compares from the start of each word: "shoe" finds "shoes", but "rain" does not find "training".
    private static bool ContainsWord(Product p, string word) =>
        SplitWords($"{p.Name} {p.Description} {p.Category} {p.Color}")
            .Any(w => w.StartsWith(word, StringComparison.OrdinalIgnoreCase));

    private static string[] SplitWords(string text) =>
        text.Split([' ', '-', '.', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);

    private void Validate(SearchCriteria c)
    {
        // An unknown category or color would silently return nothing; the message lists the valid
        // values so the caller (a person or a model) can correct the request.
        RequireKnown("category", c.Category, Categories);
        RequireKnown("color", c.Color, Colors);

        if (c.MinPrice < 0 || c.MaxPrice < 0)
        {
            throw new ArgumentException("Prices cannot be negative.");
        }

        if (c.MinPrice > c.MaxPrice)
        {
            throw new ArgumentException("The minimum price is greater than the maximum price.");
        }

        if (c.Limit is < 1 or > SearchCriteria.MaxLimit)
        {
            throw new ArgumentException($"The limit must be between 1 and {SearchCriteria.MaxLimit}.");
        }
    }

    private static void RequireKnown(string field, string? value, IReadOnlyList<string> known)
    {
        if (!IsUnset(value) && !known.Any(k => Same(k, value)))
        {
            throw new ArgumentException($"Unknown {field} '{value}'. Valid values: {string.Join(", ", known)}.");
        }
    }

    private IReadOnlyList<string> DistinctSorted(Func<Product, string> selector) =>
        [.. _products.Select(selector).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];

    private static bool IsUnset(string? value) => string.IsNullOrWhiteSpace(value);

    private static bool Same(string a, string? b) => string.Equals(a, b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
