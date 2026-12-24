using LegacySoapSim.Contracts;
using LegacySoapSim.Domain;
using Microsoft.Extensions.Options;

namespace LegacySoapSim.Services;

/// <summary>
/// In-memory implementation of the legacy payment service.
/// Expiry is evaluated lazily: a PENDING order whose deadline has passed becomes EXPIRED the next time it is touched.
/// </summary>
public sealed class PaymentService(
    TimeProvider timeProvider,
    IOptions<LegacySoapSimOptions> options,
    ILogger<PaymentService> logger) : IPaymentService
{
    private static readonly HashSet<string> SupportedCurrencies = ["ARS", "USD", "EUR"];

    // Requests arrive in parallel. Every read or change of an order holds _gate, so a payment and a
    // cancellation that arrive together cannot both succeed.
    private readonly Dictionary<string, PaymentOrder> _orders = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private int _sequence;

    public CreatePaymentResult CreatePaymentRequest(string customerRef, decimal amount, string currency, string description)
    {
        var code = Validate(customerRef, amount, currency);
        if (code != ResultCodes.Ok)
        {
            logger.LogInformation("CreatePaymentRequest rejected with {ResultCode}", code);
            return new CreatePaymentResult { ResultCode = code, ResultMessage = ResultCodes.MessageFor(code) };
        }

        // Whole seconds only, to imitate an old service.
        var now = TruncateToSeconds(timeProvider.GetUtcNow());
        PaymentOrder order;
        lock (_gate)
        {
            _sequence++;
            order = new PaymentOrder
            {
                OrderCode = $"PR{_sequence:D8}",
                CustomerRef = customerRef,
                Amount = amount,
                Currency = currency,
                Description = description ?? string.Empty,
                CreatedAt = now,
                ExpiresAt = now + options.Value.ExpiresAfter,
            };
            _orders.Add(order.OrderCode, order);
        }

        // CustomerRef is never logged, even though it is fictional.
        logger.LogInformation("CreatePaymentRequest {OrderCode} created", order.OrderCode);
        return new CreatePaymentResult
        {
            ResultCode = ResultCodes.Ok,
            ResultMessage = ResultCodes.MessageFor(ResultCodes.Ok),
            OrderCode = order.OrderCode,
            Status = order.Status,
            ExpiresAt = order.ExpiresAt.UtcDateTime,
        };
    }

    public PaymentStatusResult GetPaymentStatus(string orderCode)
    {
        lock (_gate)
        {
            if (!TryGetCurrent(orderCode, out var order))
            {
                return new PaymentStatusResult
                {
                    ResultCode = ResultCodes.OrderNotFound,
                    ResultMessage = ResultCodes.MessageFor(ResultCodes.OrderNotFound),
                    OrderCode = orderCode ?? string.Empty,
                };
            }

            return new PaymentStatusResult
            {
                ResultCode = ResultCodes.Ok,
                ResultMessage = ResultCodes.MessageFor(ResultCodes.Ok),
                OrderCode = order.OrderCode,
                Status = order.Status,
                Amount = order.Amount,
                Currency = order.Currency,
                ExpiresAt = order.ExpiresAt.UtcDateTime,
            };
        }
    }

    public CancelPaymentResult CancelPaymentRequest(string orderCode)
    {
        string code;
        PaymentStatus? status = null;
        var knownCode = "(unknown)"; // The caller can send any text, so only codes that exist are logged.
        lock (_gate)
        {
            if (!TryGetCurrent(orderCode, out var order))
            {
                code = ResultCodes.OrderNotFound;
            }
            else if (order.Status != PaymentStatus.Pending)
            {
                knownCode = order.OrderCode;
                code = ResultCodes.NotCancellable;
                status = order.Status;
            }
            else
            {
                knownCode = order.OrderCode;
                order.Status = PaymentStatus.Cancelled;
                code = ResultCodes.Ok;
                status = order.Status;
            }
        }

        logger.LogInformation("CancelPaymentRequest {OrderCode} -> {ResultCode}", knownCode, code);
        return new CancelPaymentResult
        {
            ResultCode = code,
            ResultMessage = ResultCodes.MessageFor(code),
            OrderCode = orderCode ?? string.Empty,
            Status = status,
        };
    }

    /// <summary>
    /// Demo/test hook used by the /admin endpoint. Not part of the SOAP contract.
    /// Returns the outcome and the order status after the attempt (null when the order does not exist).
    /// </summary>
    public (AdminPayOutcome Outcome, PaymentStatus? Status) MarkAsPaid(string orderCode)
    {
        lock (_gate)
        {
            if (!TryGetCurrent(orderCode, out var order))
            {
                return (AdminPayOutcome.NotFound, null);
            }

            if (order.Status != PaymentStatus.Pending)
            {
                return (AdminPayOutcome.NotPending, order.Status);
            }

            order.Status = PaymentStatus.Paid;
            logger.LogInformation("Admin marked {OrderCode} as PAID", order.OrderCode);
            return (AdminPayOutcome.Paid, order.Status);
        }
    }

    private static string Validate(string customerRef, decimal amount, string currency)
    {
        if (string.IsNullOrWhiteSpace(customerRef) || string.IsNullOrWhiteSpace(currency))
        {
            return ResultCodes.MissingField;
        }

        if (amount <= 0 || amount != decimal.Round(amount, 2))
        {
            return ResultCodes.InvalidAmount;
        }

        // Legacy systems are strict: "usd" is not "USD".
        return SupportedCurrencies.Contains(currency) ? ResultCodes.Ok : ResultCodes.InvalidCurrency;
    }

    private static DateTimeOffset TruncateToSeconds(DateTimeOffset value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerSecond), value.Offset);

    // Must be called while holding _gate.
    private bool TryGetCurrent(string? orderCode, out PaymentOrder order)
    {
        if (orderCode is null || !_orders.TryGetValue(orderCode, out var found))
        {
            order = null!;
            return false;
        }

        if (found.Status == PaymentStatus.Pending && timeProvider.GetUtcNow() >= found.ExpiresAt)
        {
            found.Status = PaymentStatus.Expired;
        }

        order = found;
        return true;
    }
}

public enum AdminPayOutcome
{
    Paid,
    NotFound,
    NotPending,
}
