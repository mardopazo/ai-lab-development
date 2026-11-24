using LegacySoapSim.Domain;
using LegacySoapSim.Services;

namespace LegacySoapSim.Admin;

/// <summary>
/// Non-SOAP helper endpoints for demos and tests. The legacy system would never have these;
/// they exist so the proxy can be exercised end to end without a real payment.
/// </summary>
public static class AdminEndpoints
{
    public const string PayRoute = "/admin/pay/{code}";

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(PayRoute, (string code, PaymentService service) =>
        {
            var (outcome, status) = service.MarkAsPaid(code);
            return outcome switch
            {
                AdminPayOutcome.Paid => Results.Ok(new { code, status = ToWire(status) }),
                AdminPayOutcome.NotFound => Results.NotFound(new { code, error = "order not found" }),
                _ => Results.Conflict(new { code, status = ToWire(status), error = "order is not PENDING" }),
            };
        });

        return app;
    }

    private static string? ToWire(PaymentStatus? status) => status?.ToString().ToUpperInvariant();
}
