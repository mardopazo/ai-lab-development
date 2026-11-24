using System.Xml.Serialization;
using LegacySoapSim.Domain;

namespace LegacySoapSim.Contracts;

[XmlType(Namespace = SoapNamespaces.Payments)]
public class CreatePaymentResult
{
    [XmlElement(Order = 1)] public string ResultCode { get; set; } = string.Empty;
    [XmlElement(Order = 2)] public string ResultMessage { get; set; } = string.Empty;
    [XmlElement(Order = 3)] public string OrderCode { get; set; } = string.Empty;
    [XmlElement(Order = 4, IsNullable = true)] public PaymentStatus? Status { get; set; }
    [XmlElement(Order = 5, IsNullable = true)] public DateTime? ExpiresAt { get; set; }
}

[XmlType(Namespace = SoapNamespaces.Payments)]
public class PaymentStatusResult
{
    [XmlElement(Order = 1)] public string ResultCode { get; set; } = string.Empty;
    [XmlElement(Order = 2)] public string ResultMessage { get; set; } = string.Empty;
    [XmlElement(Order = 3)] public string OrderCode { get; set; } = string.Empty;
    [XmlElement(Order = 4, IsNullable = true)] public PaymentStatus? Status { get; set; }
    [XmlElement(Order = 5, IsNullable = true)] public decimal? Amount { get; set; }
    [XmlElement(Order = 6)] public string Currency { get; set; } = string.Empty;
    [XmlElement(Order = 7, IsNullable = true)] public DateTime? ExpiresAt { get; set; }
}

[XmlType(Namespace = SoapNamespaces.Payments)]
public class CancelPaymentResult
{
    [XmlElement(Order = 1)] public string ResultCode { get; set; } = string.Empty;
    [XmlElement(Order = 2)] public string ResultMessage { get; set; } = string.Empty;
    [XmlElement(Order = 3)] public string OrderCode { get; set; } = string.Empty;
    [XmlElement(Order = 4, IsNullable = true)] public PaymentStatus? Status { get; set; }
}
