using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaymentsProxy;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

/// <summary>Starts the proxy and has shortcuts for its requests.</summary>
internal static class PaymentsApi
{
    public static readonly object Order = new { customerRef = "TEST-1", amount = 150.50m, currency = "ARS", description = "Test" };

    public static WebApplicationFactory<AssemblyMarker> Create(string soapUrl, string timeout = "00:00:10") =>
        new WebApplicationFactory<AssemblyMarker>().WithWebHostBuilder(b => b
            .UseSetting("LEGACY_SOAP_URL", soapUrl)
            .UseSetting("PaymentsProxy:LegacyTimeout", timeout));

    public static WebApplicationFactory<AssemblyMarker> Create(ILegacyPaymentClient legacy, TimeProvider? time = null) =>
        Create("http://unused.test/soap").WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(legacy);
            services.AddSingleton(time ?? TimeProvider.System);
        }));

    public static Task<HttpResponseMessage> PostPaymentAsync(this HttpClient client, object body, string? key = "key-1")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payments") { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return client.SendAsync(request);
    }

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    public static async Task<string?> TextAsync(this HttpResponseMessage response, string property) =>
        (await response.JsonAsync()).GetProperty(property).GetString();
}
