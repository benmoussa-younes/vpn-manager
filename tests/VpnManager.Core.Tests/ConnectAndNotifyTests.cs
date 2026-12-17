using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Notifications;
using VpnManager.Core.Presentation;
using VpnManager.Core.Runtime;
using VpnManager.Core.Services;
using VpnManager.Core.State;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

internal sealed class FakeNotifier : INotifier
{
    internal List<(string Title, string Body)> Notifications { get; } = [];

    public Task NotifyAsync(string title, string body, CancellationToken cancellationToken = default)
    {
        Notifications.Add((title, body));
        return Task.CompletedTask;
    }
}

public sealed class ConnectAndNotifyTests
{
    [Fact]
    public async Task Connecting_imports_the_profile_and_activates_it()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.StartAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Equal("wg0", Assert.Single(networkManager.Ensured));
        Assert.Equal("wg0", Assert.Single(networkManager.Activated));
        var export = Assert.Single(store.Exports);
        Assert.EndsWith("/wg0.conf", export.Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disconnecting_takes_the_connection_down()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", true, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.StopAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Equal("wg0", Assert.Single(networkManager.Deactivated));
    }

    [Fact]
    public async Task A_profile_that_cannot_be_imported_is_not_activated()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections
        {
            EnsureError = new CoreError(WireGuardErrorCodes.NetworkManagerFailed, "nmcli refused"),
        };
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.StartAsync("wg0");

        Assert.True(result.IsFailure);
        Assert.Empty(networkManager.Activated);
    }

    [Fact]
    public async Task Starting_applies_the_default_autoconnect_and_dns_policy()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.StartAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Equal(("wg0", true, 0), Assert.Single(networkManager.AutoConnectChanges));
        var dns = Assert.Single(networkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.Profile, dns.Mode);
        Assert.Contains("10.10.0.1", dns.Dns);
    }

    [Fact]
    public async Task Starting_does_not_reapply_the_profile_it_is_about_to_activate()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0-if", true, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.StartAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Empty(networkManager.Reapplied);
    }

    [Fact]
    public async Task Stopping_marks_the_profile_as_manually_disconnected()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", true, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.StopAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Equal(("wg0", false, 0), Assert.Single(networkManager.AutoConnectChanges));
    }

    [Fact]
    public async Task Setting_a_split_dns_policy_persists_and_applies_it()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", false, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");
        var policy = new TunnelPolicy(
            AutoReconnect: false,
            DnsMode: NetworkManagerDnsMode.Split,
            DnsSearchDomains: ["corp.example"]);

        var saved = await service.SetPolicyAsync("wg0", policy);

        Assert.True(saved.IsSuccess);
        var stored = service.GetPolicy("wg0");
        Assert.False(stored.AutoReconnect);
        Assert.Equal(NetworkManagerDnsMode.Split, stored.DnsMode);
        Assert.Equal(["corp.example"], stored.SearchDomains);
        Assert.Equal(("wg0", false, 0), Assert.Single(networkManager.AutoConnectChanges));
        var dns = Assert.Single(networkManager.DnsChanges);
        Assert.Equal(NetworkManagerDnsMode.Split, dns.Mode);
        Assert.Contains("corp.example", dns.Search);
    }

    [Fact]
    public async Task Stopping_an_inactive_tunnel_is_a_success()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", false, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var stopped = await service.StopAsync("wg0");

        Assert.True(stopped.IsSuccess);
        Assert.Empty(networkManager.Deactivated);
        Assert.Equal(("wg0", false, 0), Assert.Single(networkManager.AutoConnectChanges));
    }

    [Fact]
    public async Task Changing_only_autoreconnect_does_not_rewrite_dns_or_reapply()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", true, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var saved = await service.SetPolicyAsync(
            "wg0",
            new TunnelPolicy(AutoReconnect: false, DnsMode: NetworkManagerDnsMode.Profile, DnsSearchDomains: []));

        Assert.True(saved.IsSuccess);
        Assert.Empty(networkManager.DnsChanges);
        Assert.Empty(networkManager.Reapplied);
        Assert.Equal(("wg0", false, 0), Assert.Single(networkManager.AutoConnectChanges));
    }

    [Fact]
    public async Task A_failed_policy_application_leaves_the_stored_policy_unchanged()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections
        {
            PolicyError = new CoreError(WireGuardErrorCodes.NetworkManagerFailed, "network manager refused"),
        };
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", true, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");
        var before = service.GetPolicy("wg0");

        var saved = await service.SetPolicyAsync(
            "wg0",
            new TunnelPolicy(AutoReconnect: false, DnsMode: NetworkManagerDnsMode.Split, DnsSearchDomains: ["corp.example"]));

        Assert.True(saved.IsFailure);
        var after = service.GetPolicy("wg0");
        Assert.Equal(before.AutoReconnect, after.AutoReconnect);
        Assert.Equal(before.DnsMode, after.DnsMode);
        Assert.Equal(before.SearchDomains, after.SearchDomains);
    }

    [Fact]
    public async Task A_policy_change_on_an_active_connection_is_reapplied_live()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0-if", true, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var saved = await service.SetPolicyAsync(
            "wg0",
            new TunnelPolicy(AutoReconnect: true, DnsMode: NetworkManagerDnsMode.Split, DnsSearchDomains: ["corp.example"]));

        Assert.True(saved.IsSuccess);
        Assert.Equal("wg0-if", Assert.Single(networkManager.Reapplied));
    }

    [Fact]
    public async Task Split_without_a_routing_domain_is_refused()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        var service = Build(store, networkManager, owner: "alice");

        var saved = await service.SetPolicyAsync(
            "wg0",
            new TunnelPolicy(DnsMode: NetworkManagerDnsMode.Split, DnsSearchDomains: []));

        Assert.True(saved.IsFailure);
        Assert.Contains("Split DNS", saved.Error.Message, StringComparison.Ordinal);
        Assert.Empty(networkManager.DnsChanges);
    }

    [Fact]
    public async Task A_policy_change_on_an_inactive_connection_is_not_reapplied()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0-if", false, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var saved = await service.SetPolicyAsync("wg0", new TunnelPolicy(DnsMode: NetworkManagerDnsMode.Split, DnsSearchDomains: ["corp.example"]));

        Assert.True(saved.IsSuccess);
        Assert.Empty(networkManager.Reapplied);
    }

    [Fact]
    public async Task Deleting_a_profile_removes_the_networkmanager_connection_too()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", false, ["user:alice"]));
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.DeleteAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Equal("wg0", Assert.Single(networkManager.Deleted));
    }

    [Fact]
    public async Task Deleting_a_profile_never_removes_a_foreign_networkmanager_connection()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", false, ["user:someone-else"]));
        var service = Build(store, networkManager, owner: "alice");

        var result = await service.DeleteAsync("wg0");

        Assert.True(result.IsSuccess);
        Assert.Empty(networkManager.Deleted);
    }

    [Fact]
    public async Task An_operator_connect_shows_a_toast_only()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var networkManager = new FakeNetworkManagerConnections();
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), networkManager: networkManager);
        var notifier = new FakeNotifier();
        var presenter = new TunnelListPresenter(view, service, notifier: notifier);

        await presenter.StartAsync("wg0");

        Assert.Null(view.Error);
        Assert.Empty(notifier.Notifications);
        Assert.Contains(view.Toasts, toast => toast.Contains("connected", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_operator_disconnect_shows_a_toast_only()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var runtime = new FakeWireGuardRuntimeInspector();
        runtime.InterfaceNames.Add("wg0");
        var networkManager = new FakeNetworkManagerConnections();
        var service = new TunnelService(store, runtime, networkManager: networkManager);
        var notifier = new FakeNotifier();
        var presenter = new TunnelListPresenter(view, service, notifier: notifier);

        await presenter.StopAsync("wg0");

        Assert.Null(view.Error);
        Assert.Empty(notifier.Notifications);
        Assert.Contains(view.Toasts, toast => toast.Contains("disconnected", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_networkmanager_connection_resolves_to_the_interface_it_creates()
    {
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("work-vpn", "wg0", false, ["user:alice"]));
        var service = Build(new FakeWireGuardConfigStore(), networkManager, owner: "alice");

        await service.ListTunnelsAsync();

        Assert.Equal("wg0", service.ResolveInterfaceName("work-vpn"));
        Assert.Equal("wg0", service.ResolveInterfaceName("wg0"));
    }

    [Fact]
    public async Task Polling_the_transfer_computes_rates_from_consecutive_samples()
    {
        var view = new FakeTunnelView();
        var clock = new ManualTimeProvider();
        var reader = new FakeNetworkCounterReader();
        var service = new TunnelService(new FakeWireGuardConfigStore(), new FakeWireGuardRuntimeInspector());
        var presenter = new TunnelListPresenter(view, service, clock, counterReader: reader);

        reader.Counters["wg0"] = new NetworkCounters(1_000_000, 2_000_000);
        await presenter.SelectAsync("wg0");
        presenter.PollTransfer();

        Assert.Equal("0 B/s", view.TunnelTransfers["wg0"].DownloadRate);

        clock.Advance(TimeSpan.FromSeconds(2));
        reader.Counters["wg0"] = new NetworkCounters(3_000_000, 2_000_000);
        presenter.PollTransfer();

        Assert.NotEqual("0 B/s", view.TunnelTransfers["wg0"].DownloadRate);
        Assert.Equal("0 B/s", view.TunnelTransfers["wg0"].UploadRate);
    }

    private static TunnelService Build(
        FakeWireGuardConfigStore store,
        FakeNetworkManagerConnections networkManager,
        string owner)
    {
        var state = new FakeApplicationStateStore();
        state.SeedCreated("wg0");
        return new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            state,
            networkManager,
            owner);
    }
}
