using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Time.Testing;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

public class BusinessRuleTests
{
    private readonly FakeLegacyClient _legacy = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2029, 12, 31, 23, 0, 0, TimeSpan.Zero));
    private readonly HttpClient _client;

    public BusinessRuleTests()
    {
        _client = PaymentsApi.Create(_legacy, _time).CreateClient();
        LegacyStatusIs("PENDING");
    }

    private void LegacyStatusIs(string status) => _legacy.OnRead = _ =>
        new LegacyStatusResult { ResultCode = "00", Status = status, Amount = 150.50m, Currency = "ARS" };

    private static object Order(decimal amount, string currency = "ARS", string customer = "TEST-1") =>
        new { customerRef = customer, amount, currency };

    [Theory]
    [InlineData("ARS", 1_000_000)]
    [InlineData("USD", 1_000)]
    [InlineData("EUR", 1_000)]
    public async Task Amount_IsAcceptedUpToTheLimit(string currency, int max)
    {
        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(Order(max, currency))).StatusCode);

        var over = await _client.PostPaymentAsync(Order(max + 0.01m, currency), "key-2");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, over.StatusCode);
        Assert.Equal("amount_over_limit", await over.TextAsync("code"));
        Assert.Equal(1, _legacy.Creates);
    }

    [Fact]
    public async Task Limits_CanBeConfigured()
    {
        var client = PaymentsApi.Create(_legacy)
            .WithWebHostBuilder(b => b.UseSetting("PaymentsProxy:MaxAmounts:USD", "50")).CreateClient();

        Assert.Equal("amount_over_limit", await (await client.PostPaymentAsync(Order(51, "USD"))).TextAsync("code"));
        Assert.Equal(HttpStatusCode.Created, (await client.PostPaymentAsync(Order(51))).StatusCode);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("a lot")]
    public void WrongLimit_StopsTheStartup(string value)
    {
        using var wrong = PaymentsApi.Create(_legacy).WithWebHostBuilder(b => b.UseSetting("PaymentsProxy:MaxAmounts:USD", value));

        Assert.ThrowsAny<Exception>(() => wrong.CreateClient());
    }

    [Fact]
    public async Task EqualPaymentStillPending_Returns409WithItsCode()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");

        var response = await _client.PostPaymentAsync(PaymentsApi.Order, "b");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.Equal("duplicate_payment", body.GetProperty("code").GetString());
        Assert.Equal("PR00000001", body.GetProperty("existingCode").GetString());
        Assert.Equal(1, _legacy.Creates);
    }

    [Fact]
    public async Task RepeatingTheSameKey_IsNotADuplicate()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");

        Assert.Equal(HttpStatusCode.OK, (await _client.PostPaymentAsync(PaymentsApi.Order, "a")).StatusCode);
    }

    [Theory]
    [InlineData("PAID")]
    [InlineData("CANCELLED")]
    [InlineData("EXPIRED")]
    public async Task EqualPaymentNoLongerPending_IsAllowed(string status)
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        LegacyStatusIs(status);

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
    }

    [Fact]
    public async Task TheKeyOfADuplicate_CanBeUsedOnceTheOtherIsPaid()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        await _client.PostPaymentAsync(PaymentsApi.Order, "b");
        LegacyStatusIs("PAID");

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
    }

    [Theory]
    [InlineData(150.51, "ARS", "TEST-1")]
    [InlineData(150.50, "USD", "TEST-1")]
    [InlineData(150.50, "ARS", "TEST-2")]
    public async Task OtherAmountCurrencyOrCustomer_IsNotADuplicate(double amount, string currency, string customer)
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(Order((decimal)amount, currency, customer), "b")).StatusCode);
    }

    [Fact]
    public async Task LegacyServiceThatForgotThePayment_AllowsAnother()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = "02" };

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
    }

    [Fact]
    public async Task CodeThatNowBelongsToAnotherPayment_AllowsAnother()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = "00", Status = "PENDING", Amount = 7m, Currency = "USD" };

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
    }

    [Fact]
    public async Task IfThePreviousPaymentCannotBeChecked_NothingIsCreated()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        _legacy.OnRead = _ => throw new LegacyServiceException(LegacyFailure.Timeout, "Failed.");

        Assert.Equal(HttpStatusCode.GatewayTimeout, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
        Assert.Equal(1, _legacy.Creates);
    }

    [Fact]
    public async Task EqualRequestsAtTheSameTime_CreateOnlyOne()
    {
        var release = new TaskCompletionSource<LegacyCreateResult>();
        _legacy.OnCreate = _ => release.Task;

        var requests = Enumerable.Range(0, 5).Select(i => _client.PostPaymentAsync(PaymentsApi.Order, $"key-{i}")).ToList();
        await Task.Delay(200);
        release.SetResult(new LegacyCreateResult { ResultCode = "00", OrderCode = "PR00000001", Status = "PENDING" });
        var responses = await Task.WhenAll(requests);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, _legacy.Creates);
    }

    [Fact]
    public async Task AFailedCreation_DoesNotBlockTheNextOne()
    {
        var works = _legacy.OnCreate;
        _legacy.OnCreate = n => n == 1 ? throw new LegacyServiceException(LegacyFailure.Timeout, "Failed.") : works(n);
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
    }

    [Fact]
    public async Task ExpiredPayment_IsForgottenWithoutAsking()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        _time.Advance(TimeSpan.FromHours(1)); // The fake payment expires at 2030-01-01T00:00Z.

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order, "b")).StatusCode);
        Assert.Equal(0, _legacy.Reads);
    }
}
