using Microsoft.AspNetCore.Routing;
using PaymentsProxy;
using PaymentsProxy.Legacy;
using PaymentsProxy.Payments;
using PaymentsProxy.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<PaymentsProxyOptions>()
    // Without this, a limit that is not a number is skipped silently and its currency has no limit.
    .BindConfiguration(PaymentsProxyOptions.SectionName, binder => binder.ErrorOnUnknownConfiguration = true)
    .Configure<IConfiguration>((options, configuration) =>
    {
        // The short name documented in .env.example wins over appsettings.json.
        if (configuration["LEGACY_SOAP_URL"] is { Length: > 0 } url)
        {
            options.LegacySoapUrl = url;
        }
    })
    .ValidateDataAnnotations()
    .Validate(o => o.MaxAmounts.Values.All(max => max > 0), "Every PaymentsProxy:MaxAmounts value must be greater than zero.")
    .ValidateOnStart();

// In Development, ASP.NET Core throws on a malformed body. Always answer a plain 400 instead.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddCallerAuthentication();
builder.Services.AddExceptionHandler<PaymentExceptionHandler>();
// Singletons on purpose: the keys, owners and pending payments are kept in memory and shared by every request.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ILegacyPaymentClient, LegacyPaymentClient>();
builder.Services.AddSingleton<IdempotencyStore>();
builder.Services.AddSingleton<DuplicateGuard>();
builder.Services.AddSingleton<PaymentOwners>();
builder.Services.AddSingleton<PendingPayments>();
builder.Services.AddSingleton<PaymentsService>();
builder.Services.AddSingleton<PendingPaymentMonitor>();
builder.Services.AddHostedService(services => services.GetRequiredService<PendingPaymentMonitor>());

var app = builder.Build();

// The order matters. Each step wraps the ones below: the log sees the final status, and the exception handler
// sees every error. Who the caller is (authentication) comes before what it may do (authorization).
app.UseRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapPaymentEndpoints();

app.Run();
