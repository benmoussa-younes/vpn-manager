// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.Configuration;

public sealed record DnsLeakWarning(string Code, string Message);

public static class DnsLeakDetector
{
    public const string FullWithSystemDns = "dns.leak.full.system";

    public const string FullWithSplitDns = "dns.leak.full.split";

    public const string SplitWithProfileDns = "dns.leak.split.profile";

    public static DnsLeakWarning? Detect(TunnelRoutingMode routing, NetworkManagerDnsMode dns) =>
        (routing, dns) switch
        {
            (TunnelRoutingMode.Full, NetworkManagerDnsMode.System) => new DnsLeakWarning(
                FullWithSystemDns,
                "The tunnel carries every packet, but the resolver stays on the local network: queries leave outside the tunnel."),
            (TunnelRoutingMode.Full, NetworkManagerDnsMode.Split) => new DnsLeakWarning(
                FullWithSplitDns,
                "Split DNS sends only the listed domains to the tunnel resolver; every other query stays on the local resolver."),
            (TunnelRoutingMode.Split, NetworkManagerDnsMode.Profile) => new DnsLeakWarning(
                SplitWithProfileDns,
                "The profile resolver sits outside the routed prefixes, so a query can leave the tunnel."),
            _ => null,
        };
}
