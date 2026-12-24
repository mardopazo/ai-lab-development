using System.Diagnostics;
using PaymentsProxy.Security;

namespace PaymentsProxy.Payments;

/// <summary>
/// Logs every request and response. The customer reference is masked. The description and the idempotency key
/// are left out: both are free text, so they could hold anything. The token is never logged.
/// </summary>
public static class RequestLogging
{
    private const string Category = "PaymentsProxy.Requests";
    private static readonly object PaymentCode = new();
    private static readonly object ErrorCode = new();

    public static void SetPaymentCode(this HttpContext context, string code) => context.Items[PaymentCode] = code;

    public static void SetErrorCode(this HttpContext context, string code) => context.Items[ErrorCode] = code;

    /// <summary>Must be the first middleware, to see the final status of failed requests too.</summary>
    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app)
    {
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger(Category);
        return app.Use(async (context, next) =>
        {
            var method = Method(context);
            var path = SafePath(context.Request.Path);
            var trace = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
            var start = Stopwatch.GetTimestamp();
            logger.LogInformation("Request {Method} {Path} [{TraceId}]", method, path, trace);
            try
            {
                await next(context);
            }
            finally
            {
                logger.LogInformation(
                    "Response {Method} {Path} {Status} in {Elapsed:0} ms, client {Client}, payment {PaymentCode}, error {ErrorCode} [{TraceId}]",
                    method, path, context.Response.StatusCode, Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    context.ClientForLog(), context.Items[PaymentCode] ?? "-", context.Items[ErrorCode] ?? "-", trace);
            }
        });
    }

    /// <summary>Logs the data of a creation, once the body has been read.</summary>
    public static void LogCreate(this ILogger logger, CreatePaymentRequest request) =>
        logger.LogInformation(
            "Create payment for customer {Customer}: {Amount} {Currency} [{TraceId}]",
            Mask(request.CustomerRef), request.Amount, SafeCurrency(request.Currency), Activity.Current?.TraceId.ToString() ?? "-");

    /// <summary>Keeps the last two characters, and only if enough of the value stays hidden.</summary>
    public static string Mask(string? value)
    {
        const string hidden = "****";
        if (value is null || value.Length < 6)
        {
            return hidden;
        }

        var end = value[^2..];
        return end.All(char.IsAsciiLetterOrDigit) ? hidden + end : hidden;
    }

    // The caller can send any text as the currency.
    private static string SafeCurrency(string? currency) =>
        currency is { Length: 3 } && currency.All(char.IsAsciiLetter) ? currency : "(invalid)";

    // So are the path and the method: only the ones this API knows are written.
    private static string SafePath(PathString path)
    {
        const string payments = "/payments";
        var value = path.Value?.TrimEnd('/') ?? string.Empty;
        return value == payments ? payments
            : !value.StartsWith(payments + "/", StringComparison.Ordinal) ? "(other)"
            : Payment.IsCode(value[(payments.Length + 1)..]) ? value
            : payments + "/(invalid)";
    }

    private static string Method(HttpContext context) =>
        context.Request.Method is "GET" or "POST" or "DELETE" ? context.Request.Method : "(other)";
}
