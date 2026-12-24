using System.ServiceModel;
using System.Xml.Serialization;

namespace PaymentsProxy.Legacy;

/// <summary>
/// The SOAP contract as this client sees it. It is a copy on purpose: the legacy service is treated
/// as a system of someone else, known only by its WSDL.
/// </summary>
[ServiceContract(Namespace = Ns, Name = "PaymentService")]
[XmlSerializerFormat]
public interface ILegacyPaymentContract
{
    const string Ns = "urn:ailab:legacy:payments:v1";

    [OperationContract(Name = "CreatePaymentRequest")]
    Task<LegacyCreateResult> CreateAsync(string customerRef, decimal amount, string currency, string description);

    [OperationContract(Name = "GetPaymentStatus")]
    Task<LegacyStatusResult> GetStatusAsync(string orderCode);

    [OperationContract(Name = "CancelPaymentRequest")]
    Task<LegacyCancelResult> CancelAsync(string orderCode);
}

/// <summary>What every result starts with. Errors come as a code here, with HTTP 200.</summary>
public interface ILegacyResult
{
    string? ResultCode { get; }
    string? Status { get; }
}

[XmlType("CreatePaymentResult", Namespace = ILegacyPaymentContract.Ns)]
public sealed class LegacyCreateResult : ILegacyResult
{
    [XmlElement(Order = 1)] public string? ResultCode { get; set; }
    [XmlElement(Order = 2)] public string? ResultMessage { get; set; }
    [XmlElement(Order = 3)] public string? OrderCode { get; set; }
    [XmlElement(Order = 4, IsNullable = true)] public string? Status { get; set; }
    [XmlElement(Order = 5, IsNullable = true)] public DateTime? ExpiresAt { get; set; }
}

[XmlType("PaymentStatusResult", Namespace = ILegacyPaymentContract.Ns)]
public sealed class LegacyStatusResult : ILegacyResult
{
    [XmlElement(Order = 1)] public string? ResultCode { get; set; }
    [XmlElement(Order = 2)] public string? ResultMessage { get; set; }
    [XmlElement(Order = 3)] public string? OrderCode { get; set; }
    [XmlElement(Order = 4, IsNullable = true)] public string? Status { get; set; }
    [XmlElement(Order = 5, IsNullable = true)] public decimal? Amount { get; set; }
    [XmlElement(Order = 6)] public string? Currency { get; set; }
    [XmlElement(Order = 7, IsNullable = true)] public DateTime? ExpiresAt { get; set; }
}

[XmlType("CancelPaymentResult", Namespace = ILegacyPaymentContract.Ns)]
public sealed class LegacyCancelResult : ILegacyResult
{
    [XmlElement(Order = 1)] public string? ResultCode { get; set; }
    [XmlElement(Order = 2)] public string? ResultMessage { get; set; }
    [XmlElement(Order = 3)] public string? OrderCode { get; set; }
    [XmlElement(Order = 4, IsNullable = true)] public string? Status { get; set; }
}
