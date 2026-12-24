using System.Text.Json.Serialization;

namespace CatalogSearch.Catalog;

[JsonConverter(typeof(JsonStringEnumConverter<StockStatus>))]
public enum StockStatus
{
    InStock,
    OutOfStock,
    UnknownProduct,
    UnknownSize,
}

public sealed record StockCheck(string ProductId, string Size, StockStatus Status, int Quantity)
{
    public static StockCheck ForQuantity(string productId, string size, int quantity) =>
        new(productId, size, quantity > 0 ? StockStatus.InStock : StockStatus.OutOfStock, quantity);
}
