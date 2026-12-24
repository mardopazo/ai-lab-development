using System.ComponentModel.DataAnnotations;

namespace PaymentsProxy;

public sealed class PaymentsProxyOptions
{
    public const string SectionName = "PaymentsProxy";

    [Required, Url]
    public string LegacySoapUrl { get; set; } = "http://localhost:5100/soap";

    /// <summary>How long to wait for each call to the SOAP service.</summary>
    [Range(typeof(TimeSpan), "00:00:00.1", "00:05:00")]
    public TimeSpan LegacyTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How long an idempotency key is remembered.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "30.00:00:00")]
    public TimeSpan IdempotencyRetention { get; set; } = TimeSpan.FromHours(24);

    /// <summary>How often the pending payments are checked.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan PendingCheckInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The largest amount of one payment, by currency. A currency that is not here has no limit.</summary>
    public Dictionary<string, decimal> MaxAmounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
