// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using VpnManager.Core.Configuration;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.Tests;

public sealed class DnsLeakTests
{
    [Theory]
    [InlineData(TunnelRoutingMode.Full, NetworkManagerDnsMode.System, DnsLeakDetector.FullWithSystemDns)]
    [InlineData(TunnelRoutingMode.Full, NetworkManagerDnsMode.Split, DnsLeakDetector.FullWithSplitDns)]
    [InlineData(TunnelRoutingMode.Split, NetworkManagerDnsMode.Profile, DnsLeakDetector.SplitWithProfileDns)]
    public void A_leaking_combination_is_reported(
        TunnelRoutingMode routing,
        NetworkManagerDnsMode dns,
        string code)
    {
        var warning = DnsLeakDetector.Detect(routing, dns);

        Assert.NotNull(warning);
        Assert.Equal(code, warning!.Code);
        Assert.NotEmpty(warning.Message);
    }

    [Theory]
    [InlineData(TunnelRoutingMode.Full, NetworkManagerDnsMode.Profile)]
    [InlineData(TunnelRoutingMode.Split, NetworkManagerDnsMode.System)]
    [InlineData(TunnelRoutingMode.Split, NetworkManagerDnsMode.Split)]
    public void A_contained_combination_is_silent(TunnelRoutingMode routing, NetworkManagerDnsMode dns) =>
        Assert.Null(DnsLeakDetector.Detect(routing, dns));

    [Fact]
    public void A_profile_with_a_resolver_suggests_the_profile_mode()
    {
        var configuration = TestData.SampleConfiguration();

        Assert.Equal(NetworkManagerDnsMode.Profile, PolicyDefaults.DnsMode(configuration));
    }

    [Fact]
    public void A_profile_without_a_resolver_suggests_the_system_mode()
    {
        var configuration = TestData.SampleConfiguration() with
        {
            Interface = TestData.SampleConfiguration().Interface with { Dns = [] },
        };

        Assert.Equal(NetworkManagerDnsMode.System, PolicyDefaults.DnsMode(configuration));
    }
}
