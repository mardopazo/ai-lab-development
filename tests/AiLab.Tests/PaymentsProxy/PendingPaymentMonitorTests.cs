using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using PaymentsProxy;
using PaymentsProxy.Legacy;
using PaymentsProxy.Payments;

namespace AiLab.Tests.PaymentsProxy;

public sealed class PendingPaymentMonitorTests : IDisposable
{
    private readonly FakeLegacyClient _legacy = new();
    private readonly FakeTimeProvider _time = new();
    private readonly LogCapture _log = new();
    private WebApplicationFactory<AssemblyMarker>? _api;

    public void Dispose() => _api?.Dispose();

    /// <summary>Starts the proxy and creates that many payments, all different.</summary>
    private async Task<HttpClient> StartAsync(int payments = 1, bool withTimer = false)
    {
        _api = PaymentsApi.Create(_legacy, _time, withTimer).WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(_log)));
        var client = _api.CreateClient();
        for (var i = 1; i <= payments; i++)
        {
            (await client.PostPaymentAsync(new { customerRef = "TEST-1", amount = i, currency = "ARS" }, $"key-{i}")).EnsureSuccessStatusCode();
        }

        return client;
    }

    private Task CheckAsync() => _api!.Services.GetRequiredService<PendingPaymentMonitor>().CheckAsync();

    private void LegacyStatusIs(string? status, string resultCode = "00") =>
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = resultCode, Status = status, Amount = 1m, Currency = "ARS" };

    [Theory]
    [InlineData("PAID")]
    [InlineData("EXPIRED")]
    [InlineData("CANCELLED")]
    public async Task ChangedPayment_IsLoggedOnceAndNoLongerChecked(string status)
    {
        await StartAsync();
        LegacyStatusIs(status);

        await CheckAsync();
        await CheckAsync();

        Assert.Single(_log.Lines, $"Payment PR00000001 is now {status}");
        Assert.Equal(1, _legacy.Reads);
    }

    [Fact]
    public async Task PendingPayment_IsCheckedAgainWithoutLogging()
    {
        await StartAsync();
        LegacyStatusIs("PENDING");

        await CheckAsync();
        await CheckAsync();

        Assert.Equal(2, _legacy.Reads);
        Assert.DoesNotContain(_log.Lines, l => l.StartsWith("Payment "));
    }

    [Fact]
    public async Task PaymentCancelledThroughTheProxy_IsNotChecked()
    {
        var client = await StartAsync();
        (await client.DeleteAsync("/payments/PR00000001")).EnsureSuccessStatusCode();

        await CheckAsync();

        Assert.Equal(0, _legacy.Reads);
    }

    [Fact]
    public async Task PaymentTheLegacyServiceForgot_IsNoLongerChecked()
    {
        await StartAsync();
        LegacyStatusIs(null, "02");

        await CheckAsync();
        await CheckAsync();

        Assert.Single(_log.Lines, "Payment PR00000001 no longer exists in the legacy service");
        Assert.Equal(1, _legacy.Reads);
    }

    [Theory]
    [InlineData(LegacyFailure.Unreachable)]
    [InlineData(LegacyFailure.Timeout)]
    public async Task ServiceDown_StopsTheRoundAndTheNextOneContinues(LegacyFailure failure)
    {
        await StartAsync(payments: 3);
        _legacy.OnRead = _ => throw new LegacyServiceException(failure, "Failed.");

        await CheckAsync();

        Assert.Equal(1, _legacy.Reads);
        LegacyStatusIs("PAID");
        await CheckAsync();
        Assert.Equal(3, _log.Lines.Count(l => l.EndsWith("is now PAID")));
    }

    [Fact]
    public async Task FailureOfOnePayment_DoesNotStopTheOthers()
    {
        await StartAsync(payments: 4);
        _legacy.OnRead = n => n switch
        {
            1 => throw new LegacyServiceException(LegacyFailure.BadReply, "Failed."),
            2 => throw new InvalidOperationException("SECRET"),
            3 => new LegacyStatusResult { ResultCode = "00", Status = "SECRET" },
            _ => new LegacyStatusResult { ResultCode = "00", Status = "PAID" },
        };

        await CheckAsync();

        Assert.Equal(3, _log.Lines.Count(l => l.Contains("could not be checked")));
        Assert.Contains("Payment PR00000004 is now PAID", _log.Lines);
        Assert.DoesNotContain(_log.Lines, l => l.Contains("SECRET"));
        LegacyStatusIs("PAID");
        await CheckAsync();
        Assert.Equal(4, _log.Lines.Count(l => l.EndsWith("is now PAID")));
    }

    [Fact]
    public async Task Timer_ChecksEveryInterval()
    {
        await StartAsync(withTimer: true);
        LegacyStatusIs("PENDING");

        _time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(100);
        Assert.Equal(0, _legacy.Reads);

        _time.Advance(TimeSpan.FromSeconds(1));
        await WaitForAsync(() => _legacy.Reads == 1);

        LegacyStatusIs("PAID");
        await Task.Delay(100); // Lets the first round finish.
        _time.Advance(TimeSpan.FromSeconds(30));
        await WaitForAsync(() => _log.Lines.Contains("Payment PR00000001 is now PAID"));
    }

    [Fact]
    public void WrongInterval_StopsTheStartup()
    {
        using var wrong = PaymentsApi.Create(_legacy).WithWebHostBuilder(b => b.UseSetting("PaymentsProxy:PendingCheckInterval", "00:00:00"));

        Assert.ThrowsAny<Exception>(() => wrong.CreateClient());
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }
}
