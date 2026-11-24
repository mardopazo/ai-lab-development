using System.Net;
using System.Text;
using System.Xml.Linq;
using LegacySoapSim;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace AiLab.Tests.LegacySoapSim;

/// <summary>Exercises the real HTTP pipeline: WSDL, raw SOAP envelopes and the admin hook.</summary>
public class SoapEndpointTests
{
    private static readonly XNamespace Ns = "urn:ailab:legacy:payments:v1";
    private static readonly XNamespace Wsdl = "http://schemas.xmlsoap.org/wsdl/";

    private static WebApplicationFactory<AssemblyMarker> CreateFactory(bool enableAdmin, FakeTimeProvider? clock = null) =>
        new WebApplicationFactory<AssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("LegacySoapSim:EnableAdmin", enableAdmin.ToString());
            builder.UseSetting("LegacySoapSim:ExpiresAfter", "00:15:00");
            builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(clock ?? new FakeTimeProvider(new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero))));
        });

    private static async Task<XElement> CallAsync(HttpClient client, string operation, string body)
    {
        var envelope =
            $"""
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" xmlns:p="urn:ailab:legacy:payments:v1">
              <s:Body><p:{operation}>{body}</p:{operation}></s:Body>
            </s:Envelope>
            """;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/soap")
        {
            Content = new StringContent(envelope, Encoding.UTF8, "text/xml"),
        };
        request.Headers.Add("SOAPAction", $"\"urn:ailab:legacy:payments:v1/PaymentService/{operation}\"");

        var response = await client.SendAsync(request);

        // Legacy style: business errors never change the HTTP status.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = XDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.Descendants(Ns + $"{operation}Result").Single();
    }

    private static string Value(XElement result, string name) => (string)result.Element(Ns + name)!;

    [Fact]
    public async Task Wsdl_IsServedAndDeclaresTheThreeOperations()
    {
        await using var factory = CreateFactory(enableAdmin: false);
        var client = factory.CreateClient();

        var response = await client.GetAsync("/soap?wsdl");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var wsdl = XDocument.Parse(await response.Content.ReadAsStringAsync());
        var operations = wsdl.Descendants(Wsdl + "portType").Single()
            .Elements(Wsdl + "operation").Select(o => (string)o.Attribute("name")!).Order();
        Assert.Equal(["CancelPaymentRequest", "CreatePaymentRequest", "GetPaymentStatus"], operations);
    }

    [Fact]
    public async Task Soap_CreateThenCancelTwice_ReturnsLegacyCodesWithHttp200()
    {
        await using var factory = CreateFactory(enableAdmin: false);
        var client = factory.CreateClient();

        var created = await CallAsync(client, "CreatePaymentRequest",
            "<p:customerRef>CUST-0001</p:customerRef><p:amount>1500.50</p:amount><p:currency>ARS</p:currency><p:description>Demo</p:description>");
        var code = Value(created, "OrderCode");
        var firstCancel = await CallAsync(client, "CancelPaymentRequest", $"<p:orderCode>{code}</p:orderCode>");
        var secondCancel = await CallAsync(client, "CancelPaymentRequest", $"<p:orderCode>{code}</p:orderCode>");

        Assert.Equal("00", Value(created, "ResultCode"));
        Assert.Equal("PENDING", Value(created, "Status"));
        Assert.Equal("2026-01-15T10:15:00Z", Value(created, "ExpiresAt"));
        Assert.Equal("00", Value(firstCancel, "ResultCode"));
        Assert.Equal("03", Value(secondCancel, "ResultCode"));
        Assert.Equal("PEDIDO NO CANCELABLE", Value(secondCancel, "ResultMessage"));
    }

    [Fact]
    public async Task Soap_InvalidAmount_Returns01InBodyNotFault()
    {
        await using var factory = CreateFactory(enableAdmin: false);
        var client = factory.CreateClient();

        var result = await CallAsync(client, "CreatePaymentRequest",
            "<p:customerRef>CUST-0001</p:customerRef><p:amount>-1</p:amount><p:currency>ARS</p:currency><p:description>Demo</p:description>");

        Assert.Equal("01", Value(result, "ResultCode"));
        Assert.Equal("MONTO INVALIDO", Value(result, "ResultMessage"));
    }

    [Fact]
    public async Task Soap_StatusAfterDeadline_ReturnsExpired()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero));
        await using var factory = CreateFactory(enableAdmin: false, clock);
        var client = factory.CreateClient();
        var created = await CallAsync(client, "CreatePaymentRequest",
            "<p:customerRef>CUST-0001</p:customerRef><p:amount>10</p:amount><p:currency>USD</p:currency><p:description>Demo</p:description>");

        clock.Advance(TimeSpan.FromMinutes(15));
        var status = await CallAsync(client, "GetPaymentStatus", $"<p:orderCode>{Value(created, "OrderCode")}</p:orderCode>");

        Assert.Equal("EXPIRED", Value(status, "Status"));
    }

    [Fact]
    public async Task AdminPay_Enabled_MarksPaidThenConflictsOnSecondCall()
    {
        await using var factory = CreateFactory(enableAdmin: true);
        var client = factory.CreateClient();
        var created = await CallAsync(client, "CreatePaymentRequest",
            "<p:customerRef>CUST-0001</p:customerRef><p:amount>10</p:amount><p:currency>EUR</p:currency><p:description>Demo</p:description>");
        var code = Value(created, "OrderCode");

        var first = await client.PostAsync($"/admin/pay/{code}", null);
        var second = await client.PostAsync($"/admin/pay/{code}", null);
        var missing = await client.PostAsync("/admin/pay/NOPE", null);
        var status = await CallAsync(client, "GetPaymentStatus", $"<p:orderCode>{code}</p:orderCode>");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("PAID", Value(status, "Status"));
    }

    [Fact]
    public async Task AdminPay_Disabled_EndpointDoesNotExist()
    {
        await using var factory = CreateFactory(enableAdmin: false);
        var client = factory.CreateClient();

        var response = await client.PostAsync("/admin/pay/PR00000001", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
