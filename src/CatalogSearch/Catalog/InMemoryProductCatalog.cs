namespace CatalogSearch.Catalog;

/// <summary>Catalog held in memory and filtered with LINQ.</summary>
public sealed class InMemoryProductCatalog : IProductCatalog
{
    private readonly IReadOnlyList<Product> _products;
    private readonly Dictionary<string, Product> _byId;

    public InMemoryProductCatalog(IEnumerable<Product> products)
    {
        // Cheapest first; the ID breaks ties so results are always in the same order.
        _products = [.. products.OrderBy(p => p.Price).ThenBy(p => p.Id, StringComparer.Ordinal)];
        _byId = _products.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        Categories = DistinctSorted(p => p.Category);
        Colors = DistinctSorted(p => p.Color);
    }

    public IReadOnlyList<string> Categories { get; }

    public IReadOnlyList<string> Colors { get; }

    public SearchResult Search(SearchCriteria criteria)
    {
        CriteriaValidator.Validate(criteria, Categories, Colors);

        var words = SearchText.SplitWords(criteria.Text);
        var matches = _products.Where(p => Matches(p, criteria, words)).ToList();
        return new SearchResult(matches.Count, matches.Take(criteria.Limit).ToList());
    }

    public Product? Find(string productId) => _byId.GetValueOrDefault(productId);

    public StockCheck CheckStock(string productId, string size)
    {
        if (!_byId.TryGetValue(productId, out var product))
        {
            return new StockCheck(productId, size, StockStatus.UnknownProduct, 0);
        }

        var stock = product.Stock.FirstOrDefault(s => Same(s.Size, size));
        return stock is null
            ? new StockCheck(product.Id, size, StockStatus.UnknownSize, 0)
            : StockCheck.ForQuantity(product.Id, stock.Size, stock.Quantity);
    }

    private static bool Matches(Product p, SearchCriteria c, string[] words) =>
        (IsUnset(c.Category) || Same(p.Category, c.Category))
        && (IsUnset(c.Color) || Same(p.Color, c.Color))
        && (c.MinPrice is null || p.Price >= c.MinPrice)
        && (c.MaxPrice is null || p.Price <= c.MaxPrice)
        && (c.Waterproof is null || p.Waterproof == c.Waterproof)
        && MatchesStock(p, c)
        && MatchesText(p, words);

    // Size and stock are checked on the same entry: units left in another size do not count.
    private static bool MatchesStock(Product p, SearchCriteria c) =>
        p.Stock.Any(s => (IsUnset(c.Size) || Same(s.Size, c.Size)) && (!c.InStockOnly || s.Quantity > 0));

    private static bool MatchesText(Product p, string[] words)
    {
        if (words.Length == 0)
        {
            return true;
        }

        var productWords = SearchText.WordsOf(p);
        return words.All(w => productWords.Any(pw => pw.StartsWith(w, StringComparison.Ordinal)));
    }

    private IReadOnlyList<string> DistinctSorted(Func<Product, string> selector) =>
        [.. _products.Select(selector).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];

    private static bool IsUnset(string? value) => string.IsNullOrWhiteSpace(value);

    private static bool Same(string a, string? b) => string.Equals(a, b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
