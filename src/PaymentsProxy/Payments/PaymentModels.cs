using System.Text.RegularExpressions;

namespace PaymentsProxy.Payments;

public sealed record CreatePaymentRequest(string? CustomerRef, decimal? Amount, string? Currency, string? Description);

/// <param name="Status">PENDING, PAID, CANCELLED or EXPIRED.</param>
public sealed partial record Payment(string Code, string Status, decimal Amount, string Currency, DateTime? ExpiresAt)
{
    /// <summary>Whether a text from the caller has the form of the legacy codes, such as PR00000001.</summary>
    public static bool IsCode(string value) => CodeFormat().IsMatch(value);

    [GeneratedRegex(@"\APR[0-9]{8,10}\z")]
    private static partial Regex CodeFormat();
}

public sealed record CancelledPayment(string Code, string Status);

/// <summary>An error the caller can understand. <paramref name="code"/> is stable, for programs.</summary>
public sealed class PaymentException(int httpStatus, string code, string message) : Exception(message)
{
    public int HttpStatus { get; } = httpStatus;
    public string Code { get; } = code;

    /// <summary>For a duplicate, the payment that is already there.</summary>
    public string? ExistingCode { get; init; }
}
