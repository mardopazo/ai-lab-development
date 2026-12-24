namespace CatalogSearch.Catalog;

/// <summary>A fictional product. Prices are in US dollars.</summary>
public sealed record Product(
    string Id,
    string Name,
    string Category,
    string Color,
    decimal Price,
    bool Waterproof,
    string Description,
    IReadOnlyList<SizeStock> Stock);

/// <summary>Units available for one size. Products without sizes use "one-size".</summary>
public sealed record SizeStock(string Size, int Quantity);
