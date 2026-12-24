using CatalogSearch;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AiLab.Tests.CatalogSearch;

/// <summary>
/// Starts CatalogSearch with fixed settings. They win over the developer's .env file, so the tests
/// never call a paid model.
/// </summary>
public sealed class CatalogSearchFactory : WebApplicationFactory<AssemblyMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Catalog:Provider", "Json");
        builder.UseSetting("Chat:Provider", "Simulated");
    }
}
