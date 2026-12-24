using Microsoft.AspNetCore.Routing;
using PaymentsProxy;
using PaymentsProxy.Legacy;
using PaymentsProxy.Payments;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<PaymentsProxyOptions>()
    .BindConfiguration(PaymentsProxyOptions.SectionName)
    .Configure<IConfiguration>((options, configuration) =>
    {
        // The short name documented in .env.example wins over appsettings.json.
        if (configuration["LEGACY_SOAP_URL"] is { Length: > 0 } url)
        {
            options.LegacySoapUrl = url;
        }
    })
    .ValidateDataAnnotations()
    .ValidateOnStart();

// In Development, ASP.NET Core throws on a malformed body. Always answer a plain 400 instead.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<PaymentExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ILegacyPaymentClient, LegacyPaymentClient>();
builder.Services.AddSingleton<IdempotencyStore>();
builder.Services.AddSingleton<PaymentsService>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapPaymentEndpoints();

app.Run();
