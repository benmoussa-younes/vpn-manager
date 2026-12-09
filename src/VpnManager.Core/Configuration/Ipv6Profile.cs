using VpnManager.Core.Model;

namespace VpnManager.Core.Configuration;

public static class Ipv6Profile
{
    public static Ipv6Completeness Classify(TunnelConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var hasAddress = configuration.Interface.Addresses.Any(IsIpv6);
        var routes = AllowedIPs(configuration).ToArray();
        var hasRoute = routes.Any(IsIpv6);

        if (!hasAddress && !configuration.Interface.Dns.Any(IsIpv6) && !hasRoute)
        {
            return Ipv6Completeness.None;
        }

        return hasAddress && routes.Any(IsIpv6Default)
            ? Ipv6Completeness.Complete
            : Ipv6Completeness.Partial;
    }

    public static TunnelConfiguration StripIpv6(TunnelConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var settings = configuration.Interface with
        {
            Addresses = configuration.Interface.Addresses.Where(address => !IsIpv6(address)).ToArray(),
            Dns = configuration.Interface.Dns.Where(dns => !IsIpv6(dns)).ToArray(),
        };

        var peers = configuration.Peers
            .Select(peer => peer with { AllowedIPs = peer.AllowedIPs.Where(prefix => !IsIpv6(prefix)).ToArray() })
            .ToArray();

        return configuration with { Interface = settings, Peers = peers };
    }

    private static IEnumerable<string> AllowedIPs(TunnelConfiguration configuration) =>
        configuration.Peers.SelectMany(peer => peer.AllowedIPs);

    private static bool IsIpv6(string value) => value.Contains(':', StringComparison.Ordinal);

    private static bool IsIpv6Default(string value) => value.StartsWith("::/0", StringComparison.Ordinal);
}
