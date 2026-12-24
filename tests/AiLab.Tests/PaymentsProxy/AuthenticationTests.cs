using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PaymentsProxy;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

public class AuthenticationTests
{
    private readonly FakeLegacyClient _legacy = new();
    private readonly WebApplicationFactory<AssemblyMarker> _api;

    public AuthenticationTests()
    {
        _api = PaymentsApi.Create(_legacy);
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = "00", Status = "PENDING", Amount = 150.50m, Currency = "ARS" };
    }

    private HttpClient ClientWith(string? token)
    {
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string Unsigned()
    {
        static string Part(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var expires = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        return Part("""{"alg":"none","typ":"JWT"}""") + "." + Part(
            $$"""{"iss":"{{TestTokens.Issuer}}","aud":"{{TestTokens.Audience}}","sub":"client-a","scope":"{{TestTokens.Both}}","exp":{{expires}}}""") + ".";
    }

    public static TheoryData<string> InvalidTokens => ["none", "garbage", "expired", "other key", "other issuer", "other audience", "unsigned"];

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task WithoutAValidToken_Returns401AndCallsNothing(string kind)
    {
        var client = ClientWith(kind switch
        {
            "none" => null,
            "garbage" => "garbage",
            "expired" => TestTokens.Create(validFor: TimeSpan.FromMinutes(-1)),
            "other key" => TestTokens.Create(key: RandomNumberGenerator.GetBytes(32)),
            "other issuer" => TestTokens.Create(issuer: "someone-else"),
            "other audience" => TestTokens.Create(audience: "http://other.test"),
            _ => Unsigned(),
        });

        var created = await client.PostPaymentAsync(PaymentsApi.Order);

        Assert.Equal(HttpStatusCode.Unauthorized, created.StatusCode);
        Assert.Equal("unauthorized", await created.TextAsync("code"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/other")).StatusCode);
        Assert.Equal(0, _legacy.Creates + _legacy.Reads + _legacy.Cancels);
    }

    [Fact]
    public async Task WithoutAnyKeyConfigured_EveryTokenIsRejected()
    {
        using var api = new WebApplicationFactory<AssemblyMarker>().WithWebHostBuilder(b => b.UseEnvironment("Production"));
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create());

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/payments/PR00000001")).StatusCode);
    }

    [Fact]
    public async Task ReadScope_CannotCreateOrCancel()
    {
        await ClientWith(TestTokens.Create()).PostPaymentAsync(PaymentsApi.Order);
        var reader = ClientWith(TestTokens.Create(scope: "payments:read"));

        var created = await reader.PostPaymentAsync(PaymentsApi.Order);

        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
        Assert.Equal("forbidden", await created.TextAsync("code"));
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(0, _legacy.Cancels);
    }

    [Fact]
    public async Task WriteScope_CannotRead()
    {
        var writer = ClientWith(TestTokens.Create(scope: "payments:write"));

        Assert.Equal(HttpStatusCode.Created, (await writer.PostPaymentAsync(PaymentsApi.Order)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await writer.GetAsync("/payments/PR00000001")).StatusCode);
    }

    [Theory]
    [InlineData("payments:reader")]
    [InlineData("PAYMENTS:READ")]
    [InlineData("")]
    public async Task ScopeThatOnlyLooksAlike_IsForbidden(string scope) => Assert.Equal(
        HttpStatusCode.Forbidden, (await ClientWith(TestTokens.Create(scope: scope)).GetAsync("/payments/PR00000001")).StatusCode);

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task TokenWithoutClient_IsForbidden(string? client) => Assert.Equal(
        HttpStatusCode.Forbidden, (await ClientWith(TestTokens.Create(client)).PostPaymentAsync(PaymentsApi.Order)).StatusCode);

    [Fact]
    public async Task PaymentOfAnotherClient_LooksLikeOneThatDoesNotExist()
    {
        await ClientWith(TestTokens.Create("client-a")).PostPaymentAsync(PaymentsApi.Order);
        var other = ClientWith(TestTokens.Create("client-b"));

        var foreign = await (await other.GetAsync("/payments/PR00000001")).JsonAsync();
        var missing = await (await other.GetAsync("/payments/PR00000002")).JsonAsync();

        Assert.Equal("payment_not_found", foreign.GetProperty("code").GetString());
        Assert.Equal(missing.GetProperty("detail").GetString(), foreign.GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(0, _legacy.Reads + _legacy.Cancels);
    }

    [Fact]
    public async Task CodeReusedForAnotherClient_IsNotShownAsADuplicate()
    {
        // The legacy service restarted between both creations and gave the same code again.
        _legacy.OnCreate = n => Task.FromResult(new LegacyCreateResult
        {
            ResultCode = "00", OrderCode = n < 3 ? "PR00000001" : "PR00000002", Status = "PENDING",
        });
        var first = ClientWith(TestTokens.Create("client-a"));
        await first.PostPaymentAsync(PaymentsApi.Order, "a");
        await ClientWith(TestTokens.Create("client-b")).PostPaymentAsync(PaymentsApi.Order, "b");

        var again = await first.PostPaymentAsync(PaymentsApi.Order, "c");

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await first.GetAsync("/payments/PR00000001")).StatusCode);
    }

    [Fact]
    public async Task KeysAndDuplicates_AreSeparateForEachClient()
    {
        var first = await ClientWith(TestTokens.Create("client-a")).PostPaymentAsync(PaymentsApi.Order, "same-key");

        var second = await ClientWith(TestTokens.Create("client-b")).PostPaymentAsync(PaymentsApi.Order, "same-key");

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.NotEqual(await first.TextAsync("code"), await second.TextAsync("code"));
    }
}
