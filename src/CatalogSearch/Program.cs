using CatalogSearch.Catalog;
using CatalogSearch.Chat;
using CatalogSearch.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddDotEnvFile(builder.Environment.ContentRootPath);
builder.Services.AddProductCatalog();
builder.Services.AddCatalogChat();

var app = builder.Build();

// Create both now, so a missing file or a wrong setting stops the startup and not the first request.
app.Services.GetRequiredService<IProductCatalog>();
app.Services.GetRequiredService<IChatModel>();

// The chat page, in wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapChat();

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
