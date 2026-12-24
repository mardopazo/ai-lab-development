using CatalogSearch.Catalog;

namespace AiLab.Tests.CatalogSearch;

/// <summary>The behavior every catalog must have. Each provider runs all of these tests.</summary>
public abstract class ProductCatalogTests
{
    private static readonly Product[] Products =
    [
        New("JKT-A", "Rain Jacket", "jackets", "blue", 80.00m, waterproof: true, ("S", 0), ("M", 5)),
        New("JKT-B", "Wind Shell", "jackets", "red", 80.01m, waterproof: true, ("M", 3)),
        New("JKT-C", "City Parka", "jackets", "blue", 60.00m, waterproof: false, ("M", 0), ("L", 2)),
        New("RUN-A", "Racing Shoe", "running-shoes", "blue", 60.00m, waterproof: false, ("42", 1)),
    ];

    private readonly IProductCatalog _sut;

    protected ProductCatalogTests(Func<IReadOnlyList<Product>, IProductCatalog> create) => _sut = create(Products);

    private static Product New(
        string id, string name, string category, string color, decimal price, bool waterproof,
        params (string Size, int Quantity)[] stock) =>
        new(id, name, category, color, price, waterproof, "Made for tests.",
            [.. stock.Select(s => new SizeStock(s.Size, s.Quantity))]);

    private string[] SearchIds(SearchCriteria criteria) => [.. _sut.Search(criteria).Products.Select(p => p.Id)];

    // ---- Search ----

    [Fact]
    public void Search_NoFilters_ReturnsEverythingCheapestFirstThenById()
    {
        Assert.Equal(["JKT-C", "RUN-A", "JKT-A", "JKT-B"], SearchIds(new SearchCriteria()));
    }

    [Fact]
    public void Search_CombinedFilters_ReturnsOnlyProductsMatchingAll()
    {
        var ids = SearchIds(new SearchCriteria
        {
            Category = "jackets", Color = "blue", Size = "M", MaxPrice = 80m, Waterproof = true, InStockOnly = true,
        });

        Assert.Equal(["JKT-A"], ids);
    }

    [Fact]
    public void Search_PriceRange_IncludesBothEnds()
    {
        Assert.Equal(["JKT-C", "RUN-A", "JKT-A"], SearchIds(new SearchCriteria { MinPrice = 60m, MaxPrice = 80m }));
    }

    [Fact]
    public void Search_PriceLimitsWithFractionsOfACent_AreNotRounded()
    {
        Assert.Equal(["JKT-A"], SearchIds(new SearchCriteria { MinPrice = 79.999m, MaxPrice = 80.009m }));
    }

    [Fact]
    public void Search_HugePriceLimit_DoesNotOverflow()
    {
        Assert.Equal(4, _sut.Search(new SearchCriteria { MaxPrice = decimal.MaxValue }).TotalMatches);
    }

    [Theory]
    [InlineData("%")]
    [InlineData("' OR 1=1 --")]
    public void Search_TextWithSqlSyntax_IsTreatedAsPlainText(string text)
    {
        Assert.Empty(SearchIds(new SearchCriteria { Text = text }));
    }

    [Fact]
    public void Search_ReturnsCompleteProducts()
    {
        var product = Assert.Single(_sut.Search(new SearchCriteria { Text = "parka" }).Products);

        Assert.Equivalent(Products[2], product, strict: true);
    }

    [Fact]
    public void Search_WaterproofFalse_ExcludesWaterproofProducts()
    {
        Assert.Equal(["JKT-C", "RUN-A"], SearchIds(new SearchCriteria { Waterproof = false }));
    }

    [Fact]
    public void Search_SizeWithoutStockFilter_IncludesSoldOutSize()
    {
        Assert.Equal(["JKT-C", "JKT-A", "JKT-B"], SearchIds(new SearchCriteria { Size = "M" }));
    }

    [Fact]
    public void Search_SizeInStockOnly_IgnoresUnitsOfOtherSizes()
    {
        // JKT-C has units in L but none in M.
        Assert.Equal(["JKT-A", "JKT-B"], SearchIds(new SearchCriteria { Size = "M", InStockOnly = true }));
    }

    [Theory]
    [InlineData("jacket rain", "JKT-A")]
    [InlineData("SHELL", "JKT-B")]
    [InlineData("shoe blue", "RUN-A")]
    public void Search_Text_RequiresEveryWordInAnyOrderAndCase(string text, string expectedId)
    {
        Assert.Equal([expectedId], SearchIds(new SearchCriteria { Text = text }));
    }

    [Fact]
    public void Search_Text_DoesNotMatchTheMiddleOfAWord()
    {
        // "hell" is inside "Shell", but no word starts with it.
        Assert.Empty(SearchIds(new SearchCriteria { Text = "hell" }));
    }

    [Fact]
    public void Search_FilterValues_IgnoreCaseAndOuterSpaces()
    {
        Assert.Equal(["JKT-B"], SearchIds(new SearchCriteria { Category = " Jackets ", Color = "RED", Size = "m" }));
    }

    [Fact]
    public void Search_LimitBelowMatches_ReportsTheRealTotal()
    {
        var result = _sut.Search(new SearchCriteria { Limit = 1 });

        Assert.Single(result.Products);
        Assert.Equal(4, result.TotalMatches);
    }

    [Fact]
    public void Search_NoMatches_ReturnsEmptyResult()
    {
        var result = _sut.Search(new SearchCriteria { MaxPrice = 1m });

        Assert.Equal(0, result.TotalMatches);
        Assert.Empty(result.Products);
    }

    [Fact]
    public void Search_UnknownCategory_ThrowsListingValidValues()
    {
        var ex = Assert.Throws<ArgumentException>(() => _sut.Search(new SearchCriteria { Category = "laptops" }));

        Assert.Contains("jackets, running-shoes", ex.Message);
    }

    public static TheoryData<SearchCriteria> InvalidCriteria =>
    [
        new SearchCriteria { Color = "plaid" },
        new SearchCriteria { MinPrice = -1m },
        new SearchCriteria { MinPrice = 20m, MaxPrice = 10m },
        new SearchCriteria { Limit = 0 },
        new SearchCriteria { Limit = SearchCriteria.MaxLimit + 1 },
    ];

    [Theory]
    [MemberData(nameof(InvalidCriteria))]
    public void Search_InvalidCriteria_Throws(SearchCriteria criteria)
    {
        Assert.Throws<ArgumentException>(() => _sut.Search(criteria));
    }

    // ---- Find ----

    [Fact]
    public void Find_KnownId_ReturnsTheCompleteProductInAnyCase()
    {
        Assert.Equivalent(Products[2], _sut.Find("jkt-c"), strict: true);
    }

    [Fact]
    public void Find_UnknownId_ReturnsNull()
    {
        Assert.Null(_sut.Find("NOPE"));
    }

    // ---- CheckStock ----

    [Theory]
    [InlineData("jkt-a", "m", StockStatus.InStock, 5)]
    [InlineData("JKT-A", "S", StockStatus.OutOfStock, 0)]
    [InlineData("JKT-A", "XXL", StockStatus.UnknownSize, 0)]
    [InlineData("NOPE", "M", StockStatus.UnknownProduct, 0)]
    public void CheckStock_ReturnsStatusAndQuantity(string id, string size, StockStatus status, int quantity)
    {
        var check = _sut.CheckStock(id, size);

        Assert.Equal(status, check.Status);
        Assert.Equal(quantity, check.Quantity);
    }
}

public class InMemoryProductCatalogTests() : ProductCatalogTests(products => new InMemoryProductCatalog(products));
