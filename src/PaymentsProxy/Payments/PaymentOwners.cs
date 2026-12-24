using System.Collections.Concurrent;

namespace PaymentsProxy.Payments;

/// <summary>
/// Remembers which client created each payment, since the legacy service does not know about clients.
/// It lives in memory: after a restart the earlier payments belong to nobody.
/// </summary>
public sealed class PaymentOwners
{
    private readonly ConcurrentDictionary<string, string> _owners = new(StringComparer.Ordinal);

    public void Set(string code, string client) => _owners[code] = client;

    public bool IsOwner(string code, string client) => _owners.TryGetValue(code, out var owner) && owner == client;
}
