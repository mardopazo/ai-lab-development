using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaymentsProxy;
using PaymentsProxy.Payments;

namespace AiLab.Tests.PaymentsProxy;

/// <summary>The proxy against the real LegacySoapSim, over HTTP.</summary>
public sealed class EndToEndTests : IDisposable
{
    private readonly WebApplicationFactory<global::LegacySoapSim.AssemblyMarker> _soap =
        new WebApplicationFactory<global::LegacySoapSim.AssemblyMarker>().WithWebHostBuilder(b => b
            // A free port: 5100 is taken when the service is also running by hand.
            .UseSetting("urls", "http://127.0.0.1:0")
            .UseSetting("LegacySoapSim:EnableAdmin", "true"));

    private readonly HttpClient _admin;
    private readonly HttpClient _client;
    private readonly WebApplicationFactory<AssemblyMarker> _proxy;
    private readonly LogCapture _log = new();

    public EndToEndTests()
    {
        _soap.UseKestrel(0);
        _soap.StartServer();
        _admin = _soap.CreateClient();
        _proxy = PaymentsApi.Create(new Uri(_admin.BaseAddress!, "/soap").ToString())
            .WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(_log)));
        _client = _proxy.CreateClient();
    }

    public void Dispose() => _soap.Dispose();

    [Fact]
    public async Task CreatePayAndRead()
    {
        var created = await _client.PostPaymentAsync(PaymentsApi.Order);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var url = created.Headers.Location;

        var pending = await (await _client.GetAsync(url)).JsonAsync();
        Assert.Equal("PENDING", pending.GetProperty("status").GetString());
        Assert.Equal(150.50m, pending.GetProperty("amount").GetDecimal());
        Assert.Equal("ARS", pending.GetProperty("currency").GetString());
        Assert.Equal((await created.JsonAsync()).GetProperty("expiresAt").GetString(), pending.GetProperty("expiresAt").GetString());

        (await _admin.PostAsync($"/admin/pay/{pending.GetProperty("code").GetString()}", null)).EnsureSuccessStatusCode();

        Assert.Equal("PAID", await (await _client.GetAsync(url)).TextAsync("status"));
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task PaymentPaidOutsideTheProxy_IsNoticedByTheCheck()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order);
        (await _admin.PostAsync("/admin/pay/PR00000001", null)).EnsureSuccessStatusCode();

        await _proxy.Services.GetRequiredService<PendingPaymentMonitor>().CheckAsync();

        Assert.Contains("Payment PR00000001 is now PAID", _log.Lines);
    }

    [Fact]
    public async Task CreateAndCancel()
    {
        var url = (await _client.PostPaymentAsync(PaymentsApi.Order)).Headers.Location;

        var cancelled = await _client.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("CANCELLED", await cancelled.TextAsync("status"));
        Assert.Equal("CANCELLED", await (await _client.GetAsync(url)).TextAsync("status"));
    }

    [Fact]
    public async Task ErrorsOfTheRealService_AreTranslated()
    {
        Assert.Equal("invalid_amount", await (await _client.PostPaymentAsync(new { customerRef = "T", amount = 0, currency = "ARS" })).TextAsync("code"));
        Assert.Equal("invalid_currency", await (await _client.PostPaymentAsync(new { customerRef = "T", amount = 1, currency = "ars" })).TextAsync("code"));
        Assert.Equal("missing_field", await (await _client.PostPaymentAsync(new { amount = 1, currency = "ARS" })).TextAsync("code"));
        Assert.Equal("payment_not_found", await (await _client.GetAsync("/payments/PR99999999")).TextAsync("code"));
    }

    [Fact]
    public async Task DuplicateIsRejectedUntilTheFirstIsCancelled()
    {
        var first = (await _client.PostPaymentAsync(PaymentsApi.Order, "a")).Headers.Location;
        Assert.Equal("duplicate_payment", await (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).TextAsync("code"));

        await _client.DeleteAsync(first);

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
    }
}
