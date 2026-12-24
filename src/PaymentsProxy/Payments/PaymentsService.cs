using PaymentsProxy.Legacy;

namespace PaymentsProxy.Payments;

/// <summary>Runs the payment operations on the SOAP service and turns its numeric codes into clear errors.</summary>
public sealed class PaymentsService(ILegacyPaymentClient legacy, IdempotencyStore idempotency, ILogger<PaymentsService> logger)
{
    public const int MaxKeyLength = 200;

    public Task<(Payment Payment, bool Replayed)> CreateAsync(string? idempotencyKey, CreatePaymentRequest request)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > MaxKeyLength)
        {
            throw BadRequest("idempotency_key_required", $"Send an Idempotency-Key header of up to {MaxKeyLength} characters, unique for each payment.");
        }

        if (request.Amount is not { } amount)
        {
            throw BadRequest("missing_field", "customerRef, amount and currency are required.");
        }

        return idempotency.RunAsync(idempotencyKey, request, () => CreateAsync(request, amount));
    }

    public async Task<Payment> GetAsync(string code)
    {
        var result = await GetStatusWithRetryAsync(code);
        ThrowIfRejected(result);
        return result is { Status: { } status, Amount: { } amount, Currency: { } currency }
            ? new Payment(code, status, amount, currency, result.ExpiresAt)
            : throw Incomplete();
    }

    public async Task<CancelledPayment> CancelAsync(string code)
    {
        // Not retried: if the first call did cancel, the second one would say that it cannot be cancelled.
        var result = await legacy.CancelAsync(code);
        ThrowIfRejected(result);
        return new CancelledPayment(code, result.Status ?? throw Incomplete());
    }

    private async Task<Payment> CreateAsync(CreatePaymentRequest request, decimal amount)
    {
        var currency = request.Currency ?? string.Empty;
        LegacyCreateResult result;
        try
        {
            result = await legacy.CreateAsync(request.CustomerRef ?? string.Empty, amount, currency, request.Description ?? string.Empty);
        }
        catch (LegacyServiceException ex) when (ex.Failure != LegacyFailure.Unreachable)
        {
            // Never retried here. The caller can repeat it: a payment left behind cannot be paid, since nobody has its code.
            logger.LogWarning("A payment may have been created in the legacy service without returning its code ({Failure}). It will expire there", ex.Failure);
            throw;
        }

        ThrowIfRejected(result);
        return result is { OrderCode: { Length: > 0 } code, Status: { } status }
            ? new Payment(code, status, amount, currency, result.ExpiresAt)
            : throw Incomplete();
    }

    // Reading twice is harmless, so one failure is forgiven.
    private async Task<LegacyStatusResult> GetStatusWithRetryAsync(string code)
    {
        try
        {
            return await legacy.GetStatusAsync(code);
        }
        catch (LegacyServiceException ex)
        {
            logger.LogWarning("Reading a payment failed ({Failure}); trying once more", ex.Failure);
            return await legacy.GetStatusAsync(code);
        }
    }

    private static void ThrowIfRejected(ILegacyResult result)
    {
        Exception? error = result.ResultCode switch
        {
            "00" => null,
            "01" => BadRequest("invalid_amount", "The amount must be greater than zero, with up to 2 decimals."),
            "02" => new PaymentException(StatusCodes.Status404NotFound, "payment_not_found", "There is no payment with that code."),
            "03" => new PaymentException(
                StatusCodes.Status409Conflict, "payment_not_cancellable", $"Only a PENDING payment can be cancelled. This one is {result.Status ?? "in another status"}."),
            "04" => BadRequest("invalid_currency", "The currency must be ARS, USD or EUR, in capital letters."),
            "05" => BadRequest("missing_field", "customerRef, amount and currency are required."),
            _ => new LegacyServiceException(LegacyFailure.BadReply, "The legacy service replied with an unknown result code."),
        };

        if (error is not null)
        {
            throw error;
        }
    }

    private static PaymentException BadRequest(string code, string message) => new(StatusCodes.Status400BadRequest, code, message);

    private static LegacyServiceException Incomplete() =>
        new(LegacyFailure.BadReply, "The legacy service replied without all the data.");
}
