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

if (app.Services.GetRequiredService<IOptions<LegacySoapSimOptions>>().Value.EnableAdmin)
{
    app.MapAdminEndpoints();
}

app.MapGet("/", () => "LegacySoapSim. WSDL at /soap?wsdl");

app.Run();
