using System.Net.Http.Json;
using System.Text.Json;
using CatalogSearch;
using CatalogSearch.Catalog;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AiLab.Tests.CatalogSearch;

public sealed class CatalogProviderTests : IDisposable
{
    private readonly TempDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private WebApplicationFactory<AssemblyMarker> CreateFactory(string provider) =>
        new WebApplicationFactory<AssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Catalog:Provider", provider);
            builder.UseSetting("Catalog:SqlitePath", _database.DbPath);
        });

    [Fact]
    public async Task Provider_Json_DoesNotCreateADatabase()
    {
        await using var factory = CreateFactory("Json");

        Assert.IsType<InMemoryProductCatalog>(factory.Services.GetRequiredService<IProductCatalog>());
        Assert.False(File.Exists(_database.DbPath));
    }

    [Fact]
    public async Task Provider_Sqlite_CreatesTheDatabaseAndAnswersRequests()
    {
        await using var factory = CreateFactory("sqlite");

        var json = await factory.CreateClient().GetFromJsonAsync<JsonElement>("/api/products?category=jackets");

        Assert.IsType<SqliteProductCatalog>(factory.Services.GetRequiredService<IProductCatalog>());
        Assert.True(File.Exists(_database.DbPath));
        Assert.Equal(25, json.GetProperty("totalMatches").GetInt32());
    }

    [Fact]
    public void Provider_Unknown_StopsTheStartupListingValidValues()
    {
        using var factory = CreateFactory("Oracle");

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Json, Sqlite", ex.ToString());
    }
}
