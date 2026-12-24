using LegacySoapSim;
using LegacySoapSim.Admin;
using LegacySoapSim.Contracts;
using LegacySoapSim.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SoapCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOptions<LegacySoapSimOptions>()
    .Bind(builder.Configuration.GetSection(LegacySoapSimOptions.SectionName))
    .Validate(o => o.ExpiresAfter > TimeSpan.Zero, "LegacySoapSim:ExpiresAfter must be greater than zero.")
    .ValidateOnStart();

builder.Services.TryAddSingleton(TimeProvider.System);
// One instance for the whole service: the orders live in its memory. The admin endpoint uses the class
// directly, because marking an order as paid is not part of the SOAP contract.
builder.Services.AddSingleton<PaymentService>();
builder.Services.AddSingleton<IPaymentService>(sp => sp.GetRequiredService<PaymentService>());
builder.Services.AddSoapCore();

var app = builder.Build();

// On WebApplication, UseSoapEndpoint is ambiguous (IApplicationBuilder vs IEndpointRouteBuilder);
// the cast selects the endpoint-routing overload.
((IEndpointRouteBuilder)app).UseSoapEndpoint<IPaymentService>(soap =>
{
    soap.Path = "/soap";
    soap.EncoderOptions = [new SoapEncoderOptions()];
    // Keeps the order of the fields and gives a WSDL like the ones of old ASMX services.
    soap.SoapSerializer = SoapSerializer.XmlSerializer;
});

// Admin endpoints are optional and disabled by default (appsettings.Development.json turns them on).
var simOptions = app.Services.GetRequiredService<IOptions<LegacySoapSimOptions>>().Value;
if (simOptions.EnableAdmin)
{
    app.MapAdminEndpoints();
    app.Logger.LogInformation("Admin endpoints ENABLED: POST {AdminRoute}", AdminEndpoints.PayRoute);
}
else
{
    app.Logger.LogInformation(
        "Admin endpoints DISABLED (set LegacySoapSim:EnableAdmin=true to expose POST {AdminRoute})", AdminEndpoints.PayRoute);
}

app.Logger.LogInformation("Orders expire after {ExpiresAfter}", simOptions.ExpiresAfter);

app.MapGet("/", () => "LegacySoapSim. WSDL at /soap?wsdl");

app.Run();
