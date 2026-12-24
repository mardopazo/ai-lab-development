using System.Net;
using Microsoft.Extensions.Time.Testing;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

public class IdempotencyTests
{
    private readonly FakeLegacyClient _legacy = new();
    private readonly FakeTimeProvider _time = new();
    private readonly HttpClient _client;

    public IdempotencyTests() => _client = PaymentsApi.Create(_legacy, _time).CreateClient();

    [Fact]
    public async Task SameKeyAndData_ReturnsTheFirstPaymentWithoutCreatingAnother()
    {
        var first = await _client.PostPaymentAsync(PaymentsApi.Order);
        var second = await _client.PostPaymentAsync(PaymentsApi.Order);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Equal(1, _legacy.Creates);
    }

    [Fact]
    public async Task AnotherKey_CreatesAnotherPayment()
    {
        var first = await _client.PostPaymentAsync(PaymentsApi.Order, "a");
        var second = await _client.PostPaymentAsync(PaymentsApi.Order, "b");

        Assert.NotEqual(await first.TextAsync("code"), await second.TextAsync("code"));
    }

    [Fact]
    public async Task SameKeyWithOtherData_Returns422()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order);

        var response = await _client.PostPaymentAsync(new { customerRef = "TEST-1", amount = 999m, currency = "ARS", description = "Test" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("idempotency_key_reused", await response.TextAsync("code"));
        Assert.Equal(1, _legacy.Creates);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData(201)]
    public async Task MissingOrLongKey_Returns400(object? key)
    {
        var response = await _client.PostPaymentAsync(PaymentsApi.Order, key is int length ? new string('k', length) : (string?)key);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("idempotency_key_required", await response.TextAsync("code"));
        Assert.Equal(0, _legacy.Creates);
    }

    [Fact]
    public async Task RepeatedWhileTheFirstIsRunning_WaitsAndGetsTheSamePayment()
    {
        var release = new TaskCompletionSource<LegacyCreateResult>();
        _legacy.OnCreate = _ => release.Task;

        var requests = Enumerable.Range(0, 5).Select(_ => _client.PostPaymentAsync(PaymentsApi.Order)).ToList();
        await Task.Delay(200);
        Assert.All(requests, r => Assert.False(r.IsCompleted));
        release.SetResult(new LegacyCreateResult { ResultCode = "00", OrderCode = "PR00000001", Status = "PENDING" });
        var responses = await Task.WhenAll(requests);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, _legacy.Creates);
    }

    [Theory]
    [InlineData(LegacyFailure.Unreachable)]
    [InlineData(LegacyFailure.Timeout)]
    public async Task AfterAFailure_TheSameKeyCanBeTriedAgain(LegacyFailure failure)
    {
        var works = _legacy.OnCreate;
        _legacy.OnCreate = n => n == 1 ? throw new LegacyServiceException(failure, "Failed.") : works(n);

        var first = await _client.PostPaymentAsync(PaymentsApi.Order);
        var second = await _client.PostPaymentAsync(PaymentsApi.Order);

        Assert.False(first.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task AfterARejection_TheSameKeyWorksWithTheDataCorrected()
    {
        var works = _legacy.OnCreate;
        _legacy.OnCreate = n => n == 1 ? Task.FromResult(new LegacyCreateResult { ResultCode = "04" }) : works(n);

        await _client.PostPaymentAsync(new { customerRef = "TEST-1", amount = 10m, currency = "usd" });

        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order)).StatusCode);
    }

    [Fact]
    public async Task KeyIsForgottenAfterTheRetention()
    {
        await _client.PostPaymentAsync(PaymentsApi.Order);

        _time.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await _client.PostPaymentAsync(PaymentsApi.Order)).StatusCode);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Created, (await _client.PostPaymentAsync(PaymentsApi.Order)).StatusCode);
    }
}
