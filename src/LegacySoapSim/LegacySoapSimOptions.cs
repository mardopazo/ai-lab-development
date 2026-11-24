namespace LegacySoapSim;

public sealed class LegacySoapSimOptions
{
    public const string SectionName = "LegacySoapSim";

    /// <summary>How long a request stays PENDING before it becomes EXPIRED.</summary>
    public TimeSpan ExpiresAfter { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Exposes the non-SOAP helper endpoints under /admin. Keep off outside demos and tests.</summary>
    public bool EnableAdmin { get; set; }
}
