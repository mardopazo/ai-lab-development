using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

/// <summary>Answers what each test sets and counts the calls.</summary>
internal sealed class FakeLegacyClient : ILegacyPaymentClient
{
    private int _created;

    public int Creates => _created;
    public int Reads { get; private set; }
    public int Cancels { get; private set; }

    public Func<int, Task<LegacyCreateResult>> OnCreate { get; set; } = n => Task.FromResult(new LegacyCreateResult
    {
        ResultCode = "00", OrderCode = $"PR{n:D8}", Status = "PENDING", ExpiresAt = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    });

    public Func<int, LegacyStatusResult> OnRead { get; set; } = _ => new LegacyStatusResult
    {
        ResultCode = "00", Status = "PAID", Amount = 10m, Currency = "USD",
    };

    public Func<LegacyCancelResult> OnCancel { get; set; } = () => new LegacyCancelResult { ResultCode = "00", Status = "CANCELLED" };

    public Task<LegacyCreateResult> CreateAsync(string customerRef, decimal amount, string currency, string description) =>
        OnCreate(Interlocked.Increment(ref _created));

    public async Task<LegacyStatusResult> GetStatusAsync(string orderCode)
    {
        await Task.Yield();
        return OnRead(++Reads);
    }

    public async Task<LegacyCancelResult> CancelAsync(string orderCode)
    {
        await Task.Yield();
        Cancels++;
        return OnCancel();
    }
}
