using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using PaymentsProxy.Legacy;
using PaymentsProxy.Payments;

namespace AiLab.Tests.PaymentsProxy;

public class RequestLoggingTests
{
    private readonly FakeLegacyClient _legacy = new();
    private readonly LogCapture _log = new();

    private HttpClient Client() => PaymentsApi.Create(_legacy)
        .WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(_log))).CreateClient();

    private static object Secret(string currency = "ARS") =>
        new { customerRef = "SECRETCUSTOMER-77", amount = 10.5m, currency, description = "SECRETTEXT" };

    [Fact]
    public async Task Creation_IsLoggedWithoutSensitiveData()
    {
        await Client().PostPaymentAsync(Secret(), "SECRETKEY");

        Assert.Contains(_log.Lines, l => l.StartsWith("Request POST /payments ["));
        Assert.Contains(_log.Lines, l => l.StartsWith("Create payment for customer ****77: 10.5 ARS ["));
        Assert.Contains(_log.Lines, l => l.StartsWith("Response POST /payments 201 in ") && l.Contains("client client-a, payment PR00000001, error -"));
        Assert.DoesNotContain(_log.Lines, l => l.Contains("SECRET", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(LegacyFailure.Timeout, "504", "legacy_timeout")]
    [InlineData(LegacyFailure.Unreachable, "502", "legacy_unavailable")]
    [InlineData(LegacyFailure.BadReply, "502", "legacy_bad_reply")]
    public async Task Failure_IsLoggedWithItsCodeAndWithoutSensitiveData(LegacyFailure failure, string status, string code)
    {
        _legacy.OnCreate = _ => throw new LegacyServiceException(failure, "Failed.", new InvalidOperationException("SECRETCUSTOMER-77"));

        await Client().PostPaymentAsync(Secret(), "SECRETKEY");

        Assert.Contains(_log.Lines, l => l.StartsWith($"Response POST /payments {status} ") && l.Contains($"error {code}"));
        Assert.DoesNotContain(_log.Lines, l => l.Contains("SECRET", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task MalformedBody_IsNotLogged()
    {
        var client = Client();

        await client.PostAsync("/payments", new StringContent("""{"customerRef":"SECRETCUSTOMER-77","amount":"SECRET"}""", Encoding.UTF8, "application/json"));

        Assert.Contains(_log.Lines, l => l.StartsWith("Response POST /payments 400 "));
        Assert.DoesNotContain(_log.Lines, l => l.Contains("SECRET", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TextSentByTheCaller_CannotAddLines()
    {
        var client = Client();

        await client.PostPaymentAsync(Secret("ARS\nFAKE"));
        await client.GetAsync("/payments/PR1%0AFAKE");

        Assert.Contains(_log.Lines, l => l.Contains("(invalid)"));
        Assert.DoesNotContain(_log.Lines, l => l.Contains('\n'));
    }

    [Theory]
    [InlineData("GET", "/payments/SECRETCUSTOMER-77", "GET /payments/(invalid) 404")]
    [InlineData("DELETE", "/payments/SECRET%0ACUSTOMER", "DELETE /payments/(invalid) 404")]
    [InlineData("GET", "/SECRETCUSTOMER-77", "GET (other) 404")]
    [InlineData("SECRET", "/payments", "(other) /payments 405")]
    [InlineData("GET", "/payments/PR00000001", "GET /payments/PR00000001 200")]
    public async Task PathAndMethod_AreLoggedOnlyWhenKnown(string method, string path, string expected)
    {
        var client = Client();
        await client.PostPaymentAsync(PaymentsApi.Order);

        await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Contains(_log.Lines, l => l.StartsWith($"Response {expected} in "));
        Assert.DoesNotContain(_log.Lines, l => l.Contains("SECRET", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("someone@example.com", "client (hidden), payment")]
    [InlineData("a\nFAKE", "client (hidden), payment")]
    [InlineData("shop-1", "client shop-1, payment")]
    public async Task Client_IsLoggedOnlyIfItIsAPlainIdentifier(string id, string expected)
    {
        var client = Client();
        var token = TestTokens.Create(id);
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        await client.PostPaymentAsync(PaymentsApi.Order);

        Assert.Contains(_log.Lines, l => l.StartsWith("Response POST") && l.Contains(expected));
        Assert.DoesNotContain(_log.Lines, l => l.Contains(token) || l.Contains("someone@") || l.Contains("FAKE"));
    }

    [Fact]
    public async Task RejectedToken_IsNotLogged()
    {
        var client = Client();
        var token = TestTokens.Create(issuer: "someone-else");
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        await client.PostPaymentAsync(PaymentsApi.Order);

        Assert.Contains(_log.Lines, l => l.Contains(" 401 in ") && l.Contains("client -, payment -, error unauthorized"));
        Assert.DoesNotContain(_log.Lines, l => l.Contains(token) || l.Contains(token.Split('.')[1]));
    }

    [Fact]
    public async Task TextThatIsNotACode_NeverReachesTheLegacyService()
    {
        var client = Client();

        await client.GetAsync("/payments/anything");
        await client.DeleteAsync("/payments/PR00000001%0AFAKE");

        Assert.Equal(0, _legacy.Reads + _legacy.Cancels);
    }

    [Theory]
    [InlineData("CUST-DEMO-001", "****01")]
    [InlineData("123456", "****56")]
    [InlineData("12345", "****")]
    [InlineData("", "****")]
    [InlineData(null, "****")]
    [InlineData("CUSTOMER\r\n", "****")]
    public void Mask_KeepsAtMostTheLastTwoCharacters(string? value, string expected) =>
        Assert.Equal(expected, RequestLogging.Mask(value));

    /// <summary>Keeps every line, from any category, with the exception as the console would show it.</summary>
    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Dispose()
        {
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception) + (exception is null ? "" : " " + exception.ToString().ReplaceLineEndings(" ")));
    }
}
