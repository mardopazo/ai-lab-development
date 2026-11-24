using System.ServiceModel;

namespace LegacySoapSim.Contracts;

/// <summary>
/// SOAP contract of the fictional legacy payment service.
/// Parameters are flat (ASMX style) and errors travel as result codes in the body, never as HTTP errors.
/// </summary>
[ServiceContract(Namespace = SoapNamespaces.Payments, Name = "PaymentService")]
public interface IPaymentService
{
    [OperationContract]
    CreatePaymentResult CreatePaymentRequest(string customerRef, decimal amount, string currency, string description);

    [OperationContract]
    PaymentStatusResult GetPaymentStatus(string orderCode);

    [OperationContract]
    CancelPaymentResult CancelPaymentRequest(string orderCode);
}
