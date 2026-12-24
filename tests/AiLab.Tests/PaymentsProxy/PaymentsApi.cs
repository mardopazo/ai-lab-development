using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PaymentsProxy;
using PaymentsProxy.Legacy;

namespace AiLab.Tests.PaymentsProxy;

/// <summary>Starts the proxy and has shortcuts for its requests.</summary>
internal static class PaymentsApi
{
    public static readonly object Order = new { customerRef = "TEST-1", amount = 150.50m, currency = "ARS", description = "Test" };

    public static WebApplicationFactory<AssemblyMarker> Create(string soapUrl, string timeout = "00:00:10") =>
        new Factory().WithWebHostBuilder(b => b
            .UseSetting("Authentication:Schemes:Bearer:ValidIssuer", TestTokens.Issuer)
            .UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Issuer", TestTokens.Issuer)
            .UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Value", Convert.ToBase64String(TestTokens.Key))
            .UseSetting("LEGACY_SOAP_URL", soapUrl)
            .UseSetting("PaymentsProxy:LegacyTimeout", timeout));

    public static WebApplicationFactory<AssemblyMarker> Create(ILegacyPaymentClient legacy, TimeProvider? time = null, bool withTimer = false) =>
        Create("http://unused.test/soap").WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(legacy);
            services.AddSingleton(time ?? TimeProvider.System);
            if (!withTimer)
            {
                services.RemoveAll<IHostedService>(); // Moving the clock would start checks that these tests do not expect.
            }
        }));

    /// <summary>Its clients send a valid token unless the test changes it.</summary>
    private sealed class Factory : WebApplicationFactory<AssemblyMarker>
    {
        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create());
        }
    }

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
