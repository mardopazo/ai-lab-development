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

public sealed record StockCheck(string ProductId, string Size, StockStatus Status, int Quantity);
