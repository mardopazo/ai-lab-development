using CatalogSearch.Catalog;

namespace AiLab.Tests.CatalogSearch;

/// <summary>Checks the committed data/catalog.json, which the evals depend on.</summary>
public class CatalogDataTests
{
    private static readonly Product[] Products = Load();

    private static Product[] Load()
    {
        var catalog = ProductCatalog.FromJsonFile(Path.Combine(AppContext.BaseDirectory, "catalog.json"));
        // Search caps its results, so read one category at a time.
        return [.. catalog.Categories.SelectMany(c =>
            catalog.Search(new SearchCriteria { Category = c, Limit = SearchCriteria.MaxLimit }).Products)];
    }

    [Fact]
    public void Catalog_HasTheExpectedSizeAndCategories()
    {
        Assert.Equal(200, Products.Length);
        Assert.Equal(8, Products.Select(p => p.Category).Distinct().Count());
    }

    [Fact]
    public void Catalog_EveryProductIsComplete()
    {
        Assert.All(Products, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
            Assert.False(string.IsNullOrWhiteSpace(p.Description));
            Assert.False(string.IsNullOrWhiteSpace(p.Color));
            Assert.True(p.Price > 0 && p.Price == decimal.Round(p.Price, 2));
            Assert.NotEmpty(p.Stock);
            Assert.All(p.Stock, s => Assert.True(s.Quantity >= 0));
            Assert.Equal(p.Stock.Count, p.Stock.Select(s => s.Size).Distinct().Count());
        });
    }

    [Fact]
    public void Catalog_NamesAreUnique()
    {
        Assert.Equal(Products.Length, Products.Select(p => p.Name).Distinct().Count());
    }

    [Fact]
    public void Catalog_CanAnswerTheSampleEvalQueries()
    {
        // q001: waterproof jacket under 80 dollars in size M.
        Assert.Contains(Products, p => p is { Category: "jackets", Waterproof: true, Price: < 80m }
            && p.Stock.Any(s => s is { Size: "M", Quantity: > 0 }));
        // q002: blue running shoe in size 42.
        Assert.Contains(Products, p => p is { Category: "running-shoes", Color: "blue" }
            && p.Stock.Any(s => s is { Size: "42", Quantity: > 0 }));
    }
}
