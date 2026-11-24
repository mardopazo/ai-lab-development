namespace LegacySoapSim.Domain;

/// <summary>Coarse numeric result codes, the way the legacy system reports outcomes.</summary>
public static class ResultCodes
{
    public const string Ok = "00";
    public const string InvalidAmount = "01";
    public const string OrderNotFound = "02";
    public const string NotCancellable = "03";
    public const string InvalidCurrency = "04";
    public const string MissingField = "05";
    public const string InternalError = "99";

    public static string MessageFor(string code) => code switch
    {
        Ok => "OK",
        InvalidAmount => "MONTO INVALIDO",
        OrderNotFound => "PEDIDO INEXISTENTE",
        NotCancellable => "PEDIDO NO CANCELABLE",
        InvalidCurrency => "MONEDA INVALIDA",
        MissingField => "DATO OBLIGATORIO FALTANTE",
        _ => "ERROR INTERNO",
    };
}
