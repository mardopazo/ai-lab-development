namespace LegacySoapSim.Domain;

/// <summary>A payment request held in memory. Mutated only under the service lock.</summary>
public sealed class PaymentOrder
{
    public required string OrderCode { get; init; }
    public required string CustomerRef { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    public required string Description { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
}
