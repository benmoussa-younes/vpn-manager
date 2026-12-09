using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

public sealed class PolicyPresenterTests
{
    [Fact]
    public async Task Selecting_a_profile_shows_its_policy()
    {
        var (presenter, view, service) = Build();

        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");

        Assert.True(view.PolicyVisible);
        Assert.NotNull(view.Policy);
        Assert.Equal("wg0", view.Policy.Name);
        Assert.True(view.Policy.AutoReconnect);
        Assert.Equal(NetworkManagerDnsMode.Profile, view.Policy.DnsMode);
        Assert.True(view.EditorVisible);
        Assert.True(service.GetPolicy("wg0").AutoReconnect);
    }

    [Fact]
    public async Task Applying_a_policy_change_stores_it()
    {
        var (presenter, view, service) = Build();

        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: false,
            NetworkManagerDnsMode.Split,
            ["corp.example"]));

        Assert.Null(view.Error);
        var stored = service.GetPolicy("wg0");
        Assert.False(stored.AutoReconnect);
        Assert.Equal(NetworkManagerDnsMode.Split, stored.DnsMode);
        Assert.Equal(["corp.example"], stored.SearchDomains);
    }

    [Fact]
    public async Task An_invalid_search_domain_is_reported()
    {
        var (presenter, view, _) = Build();

        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: true,
            NetworkManagerDnsMode.Split,
            ["1.1.1.1;touch /tmp/x"]));

        Assert.NotNull(view.Error);
    }

    [Fact]
    public async Task Selecting_a_tunnel_with_a_leaking_combination_shows_the_banner()
    {
        var (presenter, view, _) = Build();

        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");

        Assert.Contains(view.DnsLeakWarnings, warning => warning is not null);
    }

    [Fact]
    public async Task Selecting_a_contained_tunnel_clears_the_banner()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = WithoutResolver(TestData.SampleConfigText);
        var service = new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            new FakeApplicationStateStore());
        var view = new FakeTunnelView();
        var presenter = new TunnelListPresenter(view, service);

        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");

        Assert.Null(view.DnsLeakWarnings[^1]);
    }

    [Fact]
    public async Task The_default_dns_mode_is_the_profile_mode_when_the_profile_has_a_resolver()
    {
        var (_, _, service) = Build();

        Assert.Equal(NetworkManagerDnsMode.Profile, service.GetPolicy("wg0").DnsMode);
    }

    [Fact]
    public async Task The_default_dns_mode_is_the_system_mode_when_the_profile_has_no_resolver()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = WithoutResolver(TestData.SampleConfigText);
        var service = new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            new FakeApplicationStateStore());

        Assert.Equal(NetworkManagerDnsMode.System, service.GetPolicy("wg0").DnsMode);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_contained_policy_change_does_not_ask()
    {
        var (presenter, view, _) = Build();

        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: true,
            NetworkManagerDnsMode.System,
            []));

        Assert.Equal(0, view.DnsLeakConfirms);
    }

    [Fact]
    public async Task A_policy_change_that_leaks_is_refused_when_the_operator_cancels()
    {
        var (presenter, view, service) = Build();
        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: true,
            NetworkManagerDnsMode.System,
            []));
        view.DnsLeakAnswer = false;

        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: true,
            NetworkManagerDnsMode.Profile,
            []));

        Assert.Equal(1, view.DnsLeakConfirms);
        Assert.Equal(NetworkManagerDnsMode.System, service.GetPolicy("wg0").DnsMode);
    }

    [Fact]
    public async Task A_policy_change_that_leaks_is_applied_when_the_operator_accepts()
    {
        var (presenter, view, service) = Build();
        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: true,
            NetworkManagerDnsMode.System,
            []));
        view.DnsLeakAnswer = true;

        await presenter.ApplyPolicyAsync(new TunnelPolicyInput(
            "wg0",
            AutoReconnect: true,
            NetworkManagerDnsMode.Profile,
            []));

        Assert.Equal(1, view.DnsLeakConfirms);
        Assert.Equal(NetworkManagerDnsMode.Profile, service.GetPolicy("wg0").DnsMode);
        Assert.NotNull(view.DnsLeakWarnings[^1]);
    }

    private static string WithoutResolver(string text) =>
        text.Replace("DNS = 10.10.0.1\n", string.Empty, StringComparison.Ordinal);

    private static (TunnelListPresenter Presenter, FakeTunnelView View, TunnelService Service) Build()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var state = new FakeApplicationStateStore();
        state.SeedCreated("wg0");
        var service = new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            state);
        var view = new FakeTunnelView();
        return (new TunnelListPresenter(view, service), view, service);
    }
}
