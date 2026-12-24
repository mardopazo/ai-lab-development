using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using PaymentsProxy.Legacy;

namespace PaymentsProxy.Payments;

/// <summary>The payments this proxy created that were pending the last time it looked. In memory only.</summary>
public sealed class PendingPayments
{
    private readonly ConcurrentDictionary<string, byte> _codes = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Codes => [.. _codes.Keys.Order(StringComparer.Ordinal)];

    public void Add(string code) => _codes[code] = 0;

    public void Remove(string code) => _codes.TryRemove(code, out _);
}

/// <summary>
/// Asks the legacy service every so often about the pending payments and logs the ones that changed,
/// since that service cannot notify anybody.
/// </summary>
public sealed class PendingPaymentMonitor(
    PendingPayments pending,
    ILegacyPaymentClient legacy,
    TimeProvider timeProvider,
    IOptions<PaymentsProxyOptions> options,
    ILogger<PendingPaymentMonitor> logger) : BackgroundService
{
    private readonly PeriodicTimer _timer = new(options.Value.PendingCheckInterval, timeProvider);

    /// <summary>Checks every pending payment once.</summary>
    public async Task CheckAsync(CancellationToken cancellationToken = default)
    {
        foreach (var code in pending.Codes)
        {
            try
            {
                var result = await legacy.GetStatusAsync(code).WaitAsync(cancellationToken);
                Update(code, result);
            }
            catch (LegacyServiceException ex) when (ex.Failure != LegacyFailure.BadReply)
            {
                // The others would fail too, each one after its own wait.
                logger.LogWarning("The pending payments could not be checked ({Failure}). Trying again in {Interval}", ex.Failure, options.Value.PendingCheckInterval);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // An exception that got out of here would stop the whole service. Only its type is logged: the message could quote the reply.
                logger.LogWarning("Payment {PaymentCode} could not be checked ({Error})", code, ex.GetType().Name);
            }
        }
    }

    public override void Dispose()
    {
        _timer.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // One round at a time: a slow one delays the next instead of overlapping it.
            while (await _timer.WaitForNextTickAsync(stoppingToken))
            {
                await CheckAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private void Update(string code, LegacyStatusResult result)
    {
        switch (result)
        {
            case { ResultCode: "00", Status: "PENDING" }:
                return;
            case { ResultCode: "00", Status: "PAID" or "EXPIRED" or "CANCELLED" }:
                logger.LogInformation("Payment {PaymentCode} is now {Status}", code, result.Status);
                break;
            case { ResultCode: "02" }:
                logger.LogWarning("Payment {PaymentCode} no longer exists in the legacy service", code);
                break;
            default:
                logger.LogWarning("Payment {PaymentCode} could not be checked (unexpected reply)", code);
                return;
        }

        pending.Remove(code);
    }
}
