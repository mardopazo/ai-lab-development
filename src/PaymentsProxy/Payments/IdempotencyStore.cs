using Microsoft.Extensions.Options;

namespace PaymentsProxy.Payments;

/// <summary>
/// Remembers which payment each idempotency key created, so repeating a request does not create another one.
/// It lives in memory: a restart forgets the keys.
/// </summary>
public sealed class IdempotencyStore(TimeProvider timeProvider, IOptions<PaymentsProxyOptions> options)
{
    private readonly Dictionary<(string Client, string Key), Entry> _entries = [];
    private readonly Lock _gate = new();

    /// <summary>
    /// Each client has its own keys. Runs <paramref name="create"/> for a new key. For a known one returns the first result, waiting for it if needed.
    /// A failure is not remembered, so the same key can be tried again.
    /// </summary>
    /// <exception cref="PaymentException">The key was used with other data.</exception>
    public async Task<(Payment Payment, bool Replayed)> RunAsync(
        string client, string key, CreatePaymentRequest request, Func<Task<Payment>> create)
    {
        var id = (client, key);
        Entry? existing;
        var mine = new Entry(request, timeProvider.GetUtcNow() + options.Value.IdempotencyRetention);
        // The key is taken before creating the payment. Of two equal requests that arrive together, only one
        // finds it free, and the other waits below for that result.
        lock (_gate)
        {
            RemoveExpired();
            if (!_entries.TryGetValue(id, out existing))
            {
                _entries.Add(id, mine);
            }
        }

        if (existing is not null)
        {
            // Records are compared by value, so this compares all the data of both requests.
            return existing.Request == request
                ? (await existing.Result.Task, true)
                : throw new PaymentException(
                    StatusCodes.Status422UnprocessableEntity, "idempotency_key_reused", "This Idempotency-Key was already used with different data.");
        }

        try
        {
            var payment = await create();
            mine.Result.SetResult(payment);
            return (payment, false);
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                _entries.Remove(id);
            }

            mine.Result.SetException(ex);
            _ = mine.Result.Task.Exception; // Marks it as observed when nobody else was waiting.
            throw;
        }
    }

    // Must be called while holding _gate.
    private void RemoveExpired()
    {
        var now = timeProvider.GetUtcNow();
        foreach (var (key, entry) in _entries)
        {
            if (entry.Result.Task.IsCompleted && entry.ExpiresAt <= now)
            {
                _entries.Remove(key); // Allowed while enumerating since .NET Core 3.0.
            }
        }
    }

    private sealed record Entry(CreatePaymentRequest Request, DateTimeOffset ExpiresAt)
    {
        public TaskCompletionSource<Payment> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
