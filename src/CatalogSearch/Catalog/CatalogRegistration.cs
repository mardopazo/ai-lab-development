namespace CatalogSearch.Catalog;

public enum CatalogProvider
{
    Json,
    Sqlite,
}

public static class CatalogRegistration
{
    private const string DefaultSqlitePath = "data/catalog.db";

    /// <summary>Registers the catalog chosen by the "Catalog:Provider" setting.</summary>
    public static IServiceCollection AddProductCatalog(this IServiceCollection services) =>
        services.AddSingleton(Create);

    private static IProductCatalog Create(IServiceProvider services)
    {
        var settings = services.GetRequiredService<IConfiguration>().GetSection("Catalog");
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("CatalogSearch.Catalog");
        var jsonPath = Path.Combine(AppContext.BaseDirectory, "catalog.json");

        if (ReadProvider(settings["Provider"]) == CatalogProvider.Json)
        {
            logger.LogInformation("Catalog provider: Json (in memory)");
            return new InMemoryProductCatalog(CatalogFile.Load(jsonPath));
        }

        // Relative paths start at the project folder, not at the folder the command was run from.
        var configuredPath = settings["SqlitePath"] is { Length: > 0 } value ? value : DefaultSqlitePath;
        var sqlitePath = Path.GetFullPath(
            configuredPath, services.GetRequiredService<IHostEnvironment>().ContentRootPath);

        var catalog = SqliteProductCatalog.OpenOrCreate(sqlitePath, () => CatalogFile.Load(jsonPath), out var created);
        logger.LogInformation(
            "Catalog provider: Sqlite ({State} {SqlitePath})", created ? "created" : "using existing", sqlitePath);
        return catalog;
    }

    private static CatalogProvider ReadProvider(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return CatalogProvider.Json;
        }

        // Enum.TryParse would also accept numbers, so compare against the names.
        foreach (var provider in Enum.GetValues<CatalogProvider>())
        {
            if (string.Equals(provider.ToString(), value.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return provider;
            }
        }

        // The value is left out: it can come from .env, where a key may have been pasted on the wrong line.
        throw new InvalidOperationException(
            $"Unknown Catalog:Provider. Valid values: {string.Join(", ", Enum.GetNames<CatalogProvider>())}.");
    }
}
