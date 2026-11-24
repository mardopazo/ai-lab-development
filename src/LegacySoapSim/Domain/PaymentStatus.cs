using System.Xml.Serialization;
using LegacySoapSim.Contracts;

namespace LegacySoapSim.Domain;

[XmlType(Namespace = SoapNamespaces.Payments)]
public enum PaymentStatus
{
    [XmlEnum("PENDING")] Pending,
    [XmlEnum("PAID")] Paid,
    [XmlEnum("EXPIRED")] Expired,
    [XmlEnum("CANCELLED")] Cancelled,
}
