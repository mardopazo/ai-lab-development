using CatalogSearch.Catalog;

namespace AiLab.Tests.CatalogSearch;

/// <summary>Checks the committed data/catalog.json, which the evals depend on.</summary>
public class CatalogDataTests
{
    private static readonly IReadOnlyList<Product> Products =
        CatalogFile.Load(Path.Combine(AppContext.BaseDirectory, "catalog.json"));

    [Fact]
    public void Catalog_HasTheExpectedSizeAndCategories()
    {
        Assert.Equal(200, Products.Count);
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
        Assert.Equal(Products.Count, Products.Select(p => p.Name).Distinct().Count());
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
