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
    soap.SoapSerializer = SoapSerializer.XmlSerializer;
});

// Admin endpoints are optional and disabled by default.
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
