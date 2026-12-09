using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.State;

public sealed record TunnelPolicy(
    bool AutoReconnect = true,
    NetworkManagerDnsMode DnsMode = NetworkManagerDnsMode.Profile,
    IReadOnlyList<string>? DnsSearchDomains = null)
{
    public static TunnelPolicy Default { get; } = new();

    public IReadOnlyList<string> SearchDomains => DnsSearchDomains ?? [];
}
