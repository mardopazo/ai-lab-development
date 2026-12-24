using Microsoft.AspNetCore.Mvc;

namespace PaymentsProxy.Payments;

public static class PaymentEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var payments = app.MapGroup("/payments");

        // 201 for a new payment, 200 when the key had already created it.
        payments.MapPost("/", async (
            [FromHeader(Name = IdempotencyHeader)] string? key, CreatePaymentRequest request, PaymentsService service) =>
        {
            var (payment, replayed) = await service.CreateAsync(key, request);
            return replayed ? Results.Ok(payment) : Results.Created($"/payments/{payment.Code}", payment);
        });

        payments.MapGet("/{code}", (string code, PaymentsService service) => service.GetAsync(code));
        payments.MapDelete("/{code}", (string code, PaymentsService service) => service.CancelAsync(code));
        return app;
    }
}
