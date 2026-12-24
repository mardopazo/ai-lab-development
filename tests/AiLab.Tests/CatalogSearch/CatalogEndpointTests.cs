using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CatalogSearch;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AiLab.Tests.CatalogSearch;

public class CatalogEndpointTests(WebApplicationFactory<AssemblyMarker> factory)
    : IClassFixture<WebApplicationFactory<AssemblyMarker>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Products_WithFilters_ReturnsOnlyMatchingProducts()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>(
            "/api/products?category=jackets&waterproof=true&maxPrice=80&size=M&inStockOnly=true");

        var products = json.GetProperty("products").EnumerateArray().ToList();
        Assert.NotEmpty(products);
        Assert.All(products, p =>
        {
            Assert.Equal("jackets", p.GetProperty("category").GetString());
            Assert.True(p.GetProperty("waterproof").GetBoolean());
            Assert.True(p.GetProperty("price").GetDecimal() <= 80m);
            Assert.Contains(p.GetProperty("stock").EnumerateArray(), s =>
                s.GetProperty("size").GetString() == "M" && s.GetProperty("quantity").GetInt32() > 0);
        });
    }

    [Fact]
    public async Task Products_UnknownCategory_Returns400WithValidValues()
    {
        var response = await _client.GetAsync("/api/products?category=laptops");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("running-shoes", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Stock_KnownProduct_ReturnsStatusAsText()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/products/JKT-001/stock?size=M");

        Assert.Equal("InStock", json.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("/api/products/NOPE/stock?size=M")]
    [InlineData("/api/products/JKT-001/stock?size=42")]
    public async Task Stock_UnknownProductOrSize_Returns404(string url)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url)).StatusCode);
    }
}
