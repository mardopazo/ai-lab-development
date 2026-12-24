using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using PaymentsProxy;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

/// <summary>Real HTTP against a server that misbehaves, since the SOAP client decides what each failure looks like.</summary>
public class LegacyPaymentClientTests
{
    private static LegacyPaymentClient Client(string url, double seconds = 10) =>
        new(Options.Create(new PaymentsProxyOptions { LegacySoapUrl = url, LegacyTimeout = TimeSpan.FromSeconds(seconds) }));

    private static async Task<LegacyFailure> FailureOfAsync(RequestDelegate server, double seconds = 10)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.Run(server);
        await app.StartAsync();
        using var client = Client(app.Urls.Single(), seconds);

        return (await Assert.ThrowsAsync<LegacyServiceException>(() => client.GetStatusAsync("PR00000001"))).Failure;
    }

    [Fact]
    public async Task NobodyListening_IsUnreachable()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var client = Client($"http://127.0.0.1:{port}/soap");

        var error = await Assert.ThrowsAsync<LegacyServiceException>(() => client.GetStatusAsync("PR00000001"));

        Assert.Equal(LegacyFailure.Unreachable, error.Failure);
    }

    [Fact]
    public async Task SlowReply_IsATimeout()
    {
        Assert.Equal(LegacyFailure.Timeout, await FailureOfAsync(
            async context =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), context.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                }
            },
            seconds: 0.5));
    }

    public static TheoryData<int, string, string> BadReplies => new()
    {
        { 200, "text/html", "<html>Maintenance</html>" },
        { 200, "text/xml", "this is not xml" },
        { 200, "text/xml", "" },
        { 200, "text/xml", Envelope("") },
        { 200, "text/xml", Envelope("""<GetPaymentStatusResponse xmlns="urn:ailab:legacy:payments:v1"/>""") },
        { 200, "text/xml", Envelope("""<GetPaymentStatusResponse xmlns="urn:ailab:legacy:payments:v1"><GetPaymentStatusResult><ResultCode>00</ResultCode><Amount>a lot</Amount></GetPaymentStatusResult></GetPaymentStatusResponse>""") },
        { 500, "text/xml", Envelope("<s:Fault><faultcode>s:Server</faultcode><faultstring>Broken</faultstring></s:Fault>") },
        { 503, "text/plain", "busy" },
    };

    private static string Envelope(string body) =>
        $"""<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>{body}</s:Body></s:Envelope>""";

    [Theory]
    [MemberData(nameof(BadReplies))]
    public async Task UnusableReply_IsABadReply(int status, string contentType, string body)
    {
        Assert.Equal(LegacyFailure.BadReply, await FailureOfAsync(context =>
        {
            context.Response.StatusCode = status;
            context.Response.ContentType = contentType;
            return context.Response.WriteAsync(body);
        }));
    }

    [Fact]
    public async Task WrongPath_IsUnreachable()
    {
        Assert.Equal(LegacyFailure.Unreachable, await FailureOfAsync(context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }));
    }

    [Fact]
    public async Task ConnectionCut_IsABadReply()
    {
        Assert.Equal(LegacyFailure.BadReply, await FailureOfAsync(context =>
        {
            context.Abort();
            return Task.CompletedTask;
        }));
    }
}
