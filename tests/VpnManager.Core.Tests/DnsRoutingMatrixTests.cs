// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Services;
using VpnManager.Core.State;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

/// <summary>
/// The DNS mode and the routing mode are independent: each of the three DNS
/// modes must behave the same whether the profile's AllowedIPs are a full
/// tunnel or a mesh. The routing mode itself comes from the configuration; the
/// policy only applies the DNS.
/// </summary>
public sealed class DnsRoutingMatrixTests
{
    private const string FullConfig = TestData.SampleConfigText;

    private static readonly string SplitConfig = FullConfig.Replace(
        "AllowedIPs = 0.0.0.0/0",
        "AllowedIPs = 10.10.0.0/24",
        StringComparison.Ordinal);

    [Fact]
    public async Task A_full_route_with_profile_dns_sends_the_profile_dns()
    {
        var context = Build(FullConfig);

        var result = await context.Service.SetPolicyAsync("wg0", Policy(NetworkManagerDnsMode.Profile));

        Assert.True(result.IsSuccess);
        var dns = Assert.Single(context.NetworkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.Profile, dns.Mode);
        Assert.Equal(["10.10.0.1"], dns.Dns);
        Assert.Empty(dns.Search);
        Assert.False(dns.IncludeIpv6);
        Assert.Equal(["wg0"], context.NetworkManager.Reapplied);
    }

    [Fact]
    public async Task A_full_route_with_system_dns_clears_the_profile_dns()
    {
        var context = Build(FullConfig);

        var result = await context.Service.SetPolicyAsync("wg0", Policy(NetworkManagerDnsMode.System));

        Assert.True(result.IsSuccess);
        var dns = Assert.Single(context.NetworkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.System, dns.Mode);
        Assert.Equal(["10.10.0.1"], dns.Dns);
        Assert.Empty(dns.Search);
        Assert.False(dns.IncludeIpv6);
    }

    [Fact]
    public async Task A_full_route_with_split_dns_keeps_the_profile_dns_for_the_domain()
    {
        var context = Build(FullConfig);

        var result = await context.Service.SetPolicyAsync(
            "wg0",
            Policy(NetworkManagerDnsMode.Split, ["corp.example"]));

        Assert.True(result.IsSuccess);
        var dns = Assert.Single(context.NetworkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.Split, dns.Mode);
        Assert.Equal(["10.10.0.1"], dns.Dns);
        Assert.Equal(["corp.example"], dns.Search);
    }

    [Fact]
    public async Task A_split_route_with_profile_dns_sends_the_profile_dns()
    {
        var context = Build(SplitConfig);

        var result = await context.Service.SetPolicyAsync("wg0", Policy(NetworkManagerDnsMode.Profile));

        Assert.True(result.IsSuccess);
        var dns = Assert.Single(context.NetworkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.Profile, dns.Mode);
        Assert.Equal(["10.10.0.1"], dns.Dns);
        Assert.Empty(dns.Search);
    }

    [Fact]
    public async Task A_split_route_with_system_dns_clears_the_profile_dns()
    {
        var context = Build(SplitConfig);

        var result = await context.Service.SetPolicyAsync("wg0", Policy(NetworkManagerDnsMode.System));

        Assert.True(result.IsSuccess);
        var dns = Assert.Single(context.NetworkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.System, dns.Mode);
        Assert.Equal(["10.10.0.1"], dns.Dns);
        Assert.Empty(dns.Search);
    }

    [Fact]
    public async Task A_split_route_with_split_dns_keeps_the_profile_dns_for_the_domain()
    {
        var context = Build(SplitConfig);

        var result = await context.Service.SetPolicyAsync(
            "wg0",
            Policy(NetworkManagerDnsMode.Split, ["corp.example"]));

        Assert.True(result.IsSuccess);
        var dns = Assert.Single(context.NetworkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.Split, dns.Mode);
        Assert.Equal(["10.10.0.1"], dns.Dns);
        Assert.Equal(["corp.example"], dns.Search);
    }

    [Fact]
    public async Task Split_dns_without_a_routing_domain_is_refused()
    {
        var context = Build(FullConfig);

        var result = await context.Service.SetPolicyAsync("wg0", Policy(NetworkManagerDnsMode.Split));

        Assert.True(result.IsFailure);
        Assert.Equal(WireGuardErrorCodes.DnsInvalid, result.Error.Code);
        Assert.Empty(context.NetworkManager.DnsChanges);
    }

    [Fact]
    public async Task The_dns_is_applied_before_the_autoconnect_and_reapplied_after()
    {
        var context = Build(FullConfig);

        var result = await context.Service.SetPolicyAsync("wg0", Policy(NetworkManagerDnsMode.Profile));

        Assert.True(result.IsSuccess);
        var calls = context.NetworkManager.Calls;
        var dns = calls.IndexOf("dns:wg0");
        var auto = calls.IndexOf("autoconnect:wg0");
        Assert.True(dns >= 0, string.Join(",", calls));
        Assert.True(auto < 0 || dns < auto, string.Join(",", calls));
        Assert.Equal(["wg0"], context.NetworkManager.Reapplied);
    }

    private static TunnelPolicy Policy(NetworkManagerDnsMode mode, IReadOnlyList<string>? search = null) =>
        new(AutoReconnect: true, mode, search ?? []);

    private static Context Build(string config)
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = config;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", true, ["user:alice"]));
        var state = new FakeApplicationStateStore();
        var service = new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            state,
            networkManager,
            "alice");
        return new Context(service, networkManager, state);
    }

    private sealed record Context(
        TunnelService Service,
        FakeNetworkManagerConnections NetworkManager,
        FakeApplicationStateStore State);
}
