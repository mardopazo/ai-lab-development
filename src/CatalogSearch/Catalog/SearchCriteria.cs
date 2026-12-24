namespace CatalogSearch.Catalog;

/// <summary>Filters for a catalog search. Every filter is optional and they are combined with AND.</summary>
public sealed record SearchCriteria
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    /// <summary>Words that must all start a word of the name, description, category or color.</summary>
    public string? Text { get; init; }

    public string? Category { get; init; }
    public string? Color { get; init; }
    public string? Size { get; init; }
    public decimal? MinPrice { get; init; }

    /// <summary>Inclusive upper bound.</summary>
    public decimal? MaxPrice { get; init; }

    public bool? Waterproof { get; init; }

    /// <summary>When true, keeps only products with units left, in <see cref="Size"/> if a size is given.</summary>
    public bool InStockOnly { get; init; }

    public int Limit { get; init; } = DefaultLimit;
}

/// <summary>Products are capped by the limit; <paramref name="TotalMatches"/> is not.</summary>
public sealed record SearchResult(int TotalMatches, IReadOnlyList<Product> Products);
