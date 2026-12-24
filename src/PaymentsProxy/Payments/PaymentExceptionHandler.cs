using Microsoft.AspNetCore.Diagnostics;
using PaymentsProxy.Legacy;

namespace PaymentsProxy.Payments;

/// <summary>Turns the errors of this API into problem details (RFC 9457) with a stable <c>code</c>.</summary>
public sealed class PaymentExceptionHandler(ILogger<PaymentExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        (int Status, string Code)? known = exception switch
        {
            PaymentException e => (e.HttpStatus, e.Code),
            LegacyServiceException { Failure: LegacyFailure.Timeout } => (StatusCodes.Status504GatewayTimeout, "legacy_timeout"),
            LegacyServiceException { Failure: LegacyFailure.Unreachable } => (StatusCodes.Status502BadGateway, "legacy_unavailable"),
            LegacyServiceException => (StatusCodes.Status502BadGateway, "legacy_bad_reply"),
            _ => null,
        };

        if (known is not var (status, code))
        {
            return false;
        }

        if (exception is LegacyServiceException)
        {
            // Only the type of the cause: its message could quote the reply.
            logger.LogError("{Message} Cause: {Cause}", exception.Message, exception.InnerException?.GetType().Name ?? "none");
        }

        context.SetErrorCode(code);
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (exception is PaymentException { ExistingCode: { } existing })
        {
            extensions["existingCode"] = existing;
        }

        // Written even if the client asked for another format. Returning false would turn this into a 500
        // and log the whole exception.
        await Results.Problem(exception.Message, statusCode: status, extensions: extensions)
            .ExecuteAsync(context);
        return true;
    }
}
