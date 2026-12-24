namespace CatalogSearch.Catalog;

/// <summary>Read access to the catalog. Callers do not know where the products are stored.</summary>
public interface IProductCatalog
{
    IReadOnlyList<string> Categories { get; }

    IReadOnlyList<string> Colors { get; }

    /// <exception cref="ArgumentException">A filter has a value the catalog cannot match, such as an unknown category.</exception>
    SearchResult Search(SearchCriteria criteria);

    StockCheck CheckStock(string productId, string size);
}
