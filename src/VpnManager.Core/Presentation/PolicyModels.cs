using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.Presentation;

public sealed record TunnelPolicySnapshot(
    string Name,
    bool AutoReconnect,
    NetworkManagerDnsMode DnsMode,
    IReadOnlyList<string> SearchDomains)
{
    public bool IsDnsLocked { get; init; }
}

public sealed record TunnelPolicyInput(
    string Name,
    bool AutoReconnect,
    NetworkManagerDnsMode DnsMode,
    IReadOnlyList<string> SearchDomains);
