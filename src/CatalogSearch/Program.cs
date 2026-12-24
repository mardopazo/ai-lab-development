using CatalogSearch.Catalog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IProductCatalog>(
    _ => ProductCatalog.FromJsonFile(Path.Combine(AppContext.BaseDirectory, "catalog.json")));

var app = builder.Build();

// Load the catalog now, so a missing or broken file stops the startup and not the first request.
app.Services.GetRequiredService<IProductCatalog>();

app.MapGet("/", () => "CatalogSearch. Try /api/products?category=jackets&maxPrice=80");

app.MapGet("/api/products", (
    IProductCatalog catalog,
    string? text,
    string? category,
    string? color,
    string? size,
    decimal? minPrice,
    decimal? maxPrice,
    bool? waterproof,
    bool? inStockOnly,
    int? limit) =>
{
    try
    {
        return Results.Ok(catalog.Search(new SearchCriteria
        {
            Text = text,
            Category = category,
            Color = color,
            Size = size,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            Waterproof = waterproof,
            InStockOnly = inStockOnly ?? false,
            Limit = limit ?? SearchCriteria.DefaultLimit,
        }));
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
    }
});

app.MapGet("/api/products/{id}/stock", (IProductCatalog catalog, string id, string size) =>
{
    var check = catalog.CheckStock(id, size);
    return check.Status is StockStatus.UnknownProduct or StockStatus.UnknownSize
        ? Results.NotFound(check)
        : Results.Ok(check);
});

app.Run();
