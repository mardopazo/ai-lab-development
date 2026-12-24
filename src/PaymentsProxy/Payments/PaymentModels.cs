namespace PaymentsProxy.Payments;

public sealed record CreatePaymentRequest(string? CustomerRef, decimal? Amount, string? Currency, string? Description);

/// <param name="Status">PENDING, PAID, CANCELLED or EXPIRED.</param>
public sealed record Payment(string Code, string Status, decimal Amount, string Currency, DateTime? ExpiresAt);

public sealed record CancelledPayment(string Code, string Status);

/// <summary>An error the caller can understand. <paramref name="code"/> is stable, for programs.</summary>
public sealed class PaymentException(int httpStatus, string code, string message) : Exception(message)
{
    public int HttpStatus { get; } = httpStatus;
    public string Code { get; } = code;
}
