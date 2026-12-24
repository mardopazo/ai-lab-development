namespace PaymentsProxy.Payments;

/// <summary>
/// Finds payments a client created twice by mistake: same customer, amount and currency under another idempotency key.
/// It only knows the payments this proxy created since it started.
/// </summary>
public sealed class DuplicateGuard(TimeProvider timeProvider)
{
    private readonly Dictionary<Fingerprint, Entry> _entries = [];
    private readonly Lock _gate = new();

    public readonly record struct Fingerprint(string Client, string CustomerRef, decimal Amount, string Currency);

    /// <summary>
    /// Runs <paramref name="create"/> unless an equal payment is still pending. Equal requests go one at a time,
    /// so two that arrive together cannot both pass.
    /// </summary>
    /// <param name="isPending">Tells whether the payment with that code is still pending.</param>
    /// <exception cref="PaymentException">An equal payment is pending.</exception>
    public async Task<Payment> RunAsync(Fingerprint fingerprint, Func<string, Task<bool>> isPending, Func<Task<Payment>> create)
    {
        Entry? entry;
        lock (_gate)
        {
            RemoveUnused();
            if (!_entries.TryGetValue(fingerprint, out entry))
            {
                _entries.Add(fingerprint, entry = new Entry());
            }

            entry.Users++;
        }

        try
        {
            await entry.Turn.WaitAsync();
            try
            {
                if (entry.Last is { } last && await isPending(last.Code))
                {
                    throw new PaymentException(
                        StatusCodes.Status409Conflict, "duplicate_payment", "The same customer already has a pending payment for this amount and currency.")
                    {
                        ExistingCode = last.Code,
                    };
                }

                return entry.Last = await create();
            }
            finally
            {
                entry.Turn.Release();
            }
        }
        finally
        {
            lock (_gate)
            {
                entry.Users--;
            }
        }
    }

    // Must be called while holding _gate.
    private void RemoveUnused()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var (fingerprint, entry) in _entries)
        {
            if (entry.Users == 0 && (entry.Last is null || entry.Last.ExpiresAt?.ToUniversalTime() <= now))
            {
                _entries.Remove(fingerprint);
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Turn { get; } = new(1, 1);

        /// <summary>Requests using this entry now. It cannot be removed while there is any.</summary>
        public int Users { get; set; }

        public Payment? Last { get; set; }
    }
}
