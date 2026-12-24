using System.Net;
using System.Text;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

public class PaymentEndpointTests
{
    private readonly FakeLegacyClient _legacy = new();

    private HttpClient Client() => PaymentsApi.Create(_legacy).CreateClient();

    /// <summary>A client that already created PR00000001, since each one only sees its own payments.</summary>
    private async Task<HttpClient> OwnerAsync()
    {
        var client = Client();
        (await client.PostPaymentAsync(PaymentsApi.Order)).EnsureSuccessStatusCode();
        return client;
    }

    private static LegacyServiceException Failure(LegacyFailure failure) => new(failure, "Failed.");

    [Fact]
    public async Task Create_ReturnsThePaymentAndWhereToReadIt()
    {
        var response = await Client().PostPaymentAsync(PaymentsApi.Order);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/payments/PR00000001", response.Headers.Location?.ToString());
        var body = await response.JsonAsync();
        Assert.Equal("PR00000001", body.GetProperty("code").GetString());
        Assert.Equal("PENDING", body.GetProperty("status").GetString());
        Assert.Equal(150.50m, body.GetProperty("amount").GetDecimal());
        Assert.Equal("2030-01-01T00:00:00Z", body.GetProperty("expiresAt").GetString());
    }

    [Theory]
    [InlineData("01", 400, "invalid_amount")]
    [InlineData("04", 400, "invalid_currency")]
    [InlineData("05", 400, "missing_field")]
    [InlineData("99", 502, "legacy_bad_reply")]
    public async Task Create_RejectedByTheLegacyService_ReturnsAClearError(string resultCode, int status, string code)
    {
        _legacy.OnCreate = _ => Task.FromResult(new LegacyCreateResult { ResultCode = resultCode });

        var response = await Client().PostPaymentAsync(PaymentsApi.Order);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(code, await response.TextAsync("code"));
    }

    [Fact]
    public async Task Create_WithoutAmount_FailsWithoutCallingTheLegacyService()
    {
        var response = await Client().PostPaymentAsync(new { customerRef = "TEST-1", currency = "ARS" });

        Assert.Equal("missing_field", await response.TextAsync("code"));
        Assert.Equal(0, _legacy.Creates);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"amount":"a lot"}""")]
    [InlineData("")]
    public async Task Create_MalformedBody_Returns400(string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"), Headers = { { "Idempotency-Key", "k" } },
        };

        var response = await Client().SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _legacy.Creates);
    }

    [Theory]
    [InlineData(LegacyFailure.Unreachable, 502, "legacy_unavailable")]
    [InlineData(LegacyFailure.BadReply, 502, "legacy_bad_reply")]
    [InlineData(LegacyFailure.Timeout, 504, "legacy_timeout")]
    public async Task Create_LegacyFailure_IsReportedAndNotRetried(LegacyFailure failure, int status, string code)
    {
        _legacy.OnCreate = _ => throw Failure(failure);

        var response = await Client().PostPaymentAsync(PaymentsApi.Order);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(code, await response.TextAsync("code"));
        Assert.Equal(1, _legacy.Creates);
    }

    [Fact]
    public async Task Get_OneFailure_IsRetried()
    {
        _legacy.OnRead = n => n == 1
            ? throw Failure(LegacyFailure.Timeout)
            : new LegacyStatusResult { ResultCode = "00", Status = "PAID", Amount = 10m, Currency = "USD" };

        var response = await (await OwnerAsync()).GetAsync("/payments/PR00000001");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("PAID", await response.TextAsync("status"));
    }

    [Fact]
    public async Task Get_TwoFailures_StopsTrying()
    {
        _legacy.OnRead = _ => throw Failure(LegacyFailure.Timeout);

        Assert.Equal(HttpStatusCode.GatewayTimeout, (await (await OwnerAsync()).GetAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(2, _legacy.Reads);
    }

    [Fact]
    public async Task Get_PaymentTheLegacyServiceForgot_Returns404()
    {
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = "02" };

        var response = await (await OwnerAsync()).GetAsync("/payments/PR00000001");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("payment_not_found", await response.TextAsync("code"));
        Assert.Equal(1, _legacy.Reads);
    }

    [Fact]
    public async Task Error_ForAClientThatAsksForXml_KeepsItsStatusAndCode()
    {
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = "02" };
        var client = Client();
        client.DefaultRequestHeaders.Add("Accept", "text/xml");

        var response = await client.GetAsync("/payments/PR00000009");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("payment_not_found", await response.TextAsync("code"));
    }

    [Fact]
    public async Task Get_ReplyWithoutStatus_Returns502()
    {
        _legacy.OnRead = _ => new LegacyStatusResult { ResultCode = "00", Amount = 10m, Currency = "USD" };

        Assert.Equal(HttpStatusCode.BadGateway, (await (await OwnerAsync()).GetAsync("/payments/PR00000001")).StatusCode);
    }

    [Fact]
    public async Task Cancel_NotPending_Returns409WithTheStatus()
    {
        _legacy.OnCancel = () => new LegacyCancelResult { ResultCode = "03", Status = "PAID" };

        var response = await (await OwnerAsync()).DeleteAsync("/payments/PR00000001");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("PAID", await response.TextAsync("detail"));
    }

    [Fact]
    public async Task Cancel_Failure_IsNotRetried()
    {
        _legacy.OnCancel = () => throw Failure(LegacyFailure.Timeout);

        Assert.Equal(HttpStatusCode.GatewayTimeout, (await (await OwnerAsync()).DeleteAsync("/payments/PR00000001")).StatusCode);
        Assert.Equal(1, _legacy.Cancels);
    }

    [Theory]
    [InlineData("LEGACY_SOAP_URL", "not-a-url")]
    [InlineData("PaymentsProxy:LegacyTimeout", "00:00:00")]
    public void WrongSetting_StopsTheStartup(string setting, string value)
    {
        using var wrong = PaymentsApi.Create("http://unused.test/soap").WithWebHostBuilder(b => b.UseSetting(setting, value));

        Assert.ThrowsAny<Exception>(() => wrong.CreateClient());
    }
}
