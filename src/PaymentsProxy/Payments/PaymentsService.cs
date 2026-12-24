using System.Globalization;
using Microsoft.Extensions.Options;
using PaymentsProxy.Legacy;

namespace PaymentsProxy.Payments;

/// <summary>Runs the payment operations on the SOAP service and turns its numeric codes into clear errors.</summary>
public sealed class PaymentsService(
    ILegacyPaymentClient legacy,
    IdempotencyStore idempotency,
    DuplicateGuard duplicates,
    PaymentOwners owners,
    PendingPayments pending,
    IOptions<PaymentsProxyOptions> options,
    ILogger<PaymentsService> logger)
{
    public const int MaxKeyLength = 200;

    public Task<(Payment Payment, bool Replayed)> CreateAsync(string client, string? idempotencyKey, CreatePaymentRequest request)
    {
        logger.LogCreate(request);
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > MaxKeyLength)
        {
            throw BadRequest("idempotency_key_required", $"Send an Idempotency-Key header of up to {MaxKeyLength} characters, unique for each payment.");
        }

        if (request.Amount is not { } amount)
        {
            throw BadRequest("missing_field", "customerRef, amount and currency are required.");
        }

        // From the outside in: a known key returns its first result, then the limit, then the duplicates,
        // and only then the SOAP service is called. The key goes first: repeating a request is not a duplicate.
        return idempotency.RunAsync(client, idempotencyKey, request, () =>
        {
            var currency = request.Currency ?? string.Empty;
            ThrowIfOverLimit(amount, currency);
            return duplicates.RunAsync(
                new DuplicateGuard.Fingerprint(client, request.CustomerRef ?? string.Empty, amount, currency),
                code => IsPendingAsync(client, code, amount, currency),
                () => CreateAsync(client, request, amount, currency));
        });
    }

    public async Task<Payment> GetAsync(string client, string code)
    {
        ThrowIfNotOwner(client, code);
        var result = await GetStatusWithRetryAsync(code);
        ThrowIfRejected(result);
        return result is { Status: { } status, Amount: { } amount, Currency: { } currency }
            ? new Payment(code, status, amount, currency, result.ExpiresAt)
            : throw Incomplete();
    }

    public async Task<CancelledPayment> CancelAsync(string client, string code)
    {
        ThrowIfNotOwner(client, code);

        // Not retried: if the first call did cancel, the second one would say that it cannot be cancelled.
        var result = await legacy.CancelAsync(code);
        ThrowIfRejected(result);
        pending.Remove(code);
        return new CancelledPayment(code, result.Status ?? throw Incomplete());
    }

    private async Task<Payment> CreateAsync(string client, CreatePaymentRequest request, decimal amount, string currency)
    {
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
        // A code with another format could not be read later, and it is written in the log.
        if (result is not { OrderCode: { } code, Status: { } status } || !Payment.IsCode(code))
        {
            throw Incomplete();
        }

        owners.Set(code, client);
        pending.Add(code);
        return new Payment(code, status, amount, currency, result.ExpiresAt);
    }

    private void ThrowIfOverLimit(decimal amount, string currency)
    {
        if (options.Value.MaxAmounts.TryGetValue(currency, out var max) && amount > max)
        {
            throw new PaymentException(
                StatusCodes.Status422UnprocessableEntity,
                "amount_over_limit",
                string.Create(CultureInfo.InvariantCulture, $"The largest amount for one payment in {currency} is {max}."));
        }
    }

    private async Task<bool> IsPendingAsync(string client, string code, decimal amount, string currency)
    {
        if (!owners.IsOwner(code, client))
        {
            return false; // The legacy service restarted and gave the code to another client.
        }

        var result = await GetStatusWithRetryAsync(code);
        if (result.ResultCode == "02")
        {
            return false; // The legacy service restarted and forgot it.
        }

        ThrowIfRejected(result);

        // After a restart the code can belong to another payment.
        return result.Status == "PENDING" && result.Amount == amount && result.Currency == currency;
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

    // The answer is the same as for a code that does not exist, so nobody can find out which ones do.
    // Texts that are not codes stop here too: the legacy service writes what it gets in its log.
    private void ThrowIfNotOwner(string client, string code)
    {
        if (!Payment.IsCode(code) || !owners.IsOwner(code, client))
        {
            throw NotFound();
        }
    }

    private static void ThrowIfRejected(ILegacyResult result)
    {
        Exception? error = result.ResultCode switch
        {
            "00" => null,
            "01" => BadRequest("invalid_amount", "The amount must be greater than zero, with up to 2 decimals."),
            "02" => NotFound(),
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

    private static PaymentException NotFound() =>
        new(StatusCodes.Status404NotFound, "payment_not_found", "There is no payment with that code.");

    private static PaymentException BadRequest(string code, string message) => new(StatusCodes.Status400BadRequest, code, message);

    private static LegacyServiceException Incomplete() =>
        new(LegacyFailure.BadReply, "The legacy service replied without all the data.");
}
