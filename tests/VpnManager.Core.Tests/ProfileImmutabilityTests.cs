// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;
using VpnManager.Core.State;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

public sealed class ProfileImmutabilityTests
{
    [Fact]
    public void Saving_an_imported_profile_is_refused()
    {
        var (service, _) = Build("imported");
        var configuration = TestData.SampleConfiguration();

        var saved = service.Update(configuration with
        {
            Interface = configuration.Interface with { Mtu = 1300 },
        });

        Assert.True(saved.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ProfileImportedImmutable, saved.Error.Code);
    }

    [Fact]
    public void Saving_a_created_profile_is_allowed()
    {
        var (service, _) = Build("created");
        var configuration = TestData.SampleConfiguration();

        var saved = service.Update(configuration with
        {
            Interface = configuration.Interface with { Mtu = 1300 },
        });

        Assert.True(saved.IsSuccess);
    }

    [Fact]
    public async Task Changing_the_dns_mode_of_an_imported_profile_is_refused()
    {
        var (service, _) = Build("imported");
        var current = service.GetPolicy("wg0");

        var changed = await service.SetPolicyAsync(
            "wg0",
            current with { DnsMode = NetworkManagerDnsMode.System, DnsSearchDomains = [] });

        Assert.True(changed.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ProfileImportedImmutable, changed.Error.Code);
    }

    [Fact]
    public async Task Changing_the_search_domains_of_an_imported_profile_is_refused()
    {
        var (service, _) = Build("imported");
        var current = service.GetPolicy("wg0");

        var changed = await service.SetPolicyAsync(
            "wg0",
            current with { DnsMode = NetworkManagerDnsMode.Split, DnsSearchDomains = ["corp.example"] });

        Assert.True(changed.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ProfileImportedImmutable, changed.Error.Code);
    }

    [Fact]
    public async Task Changing_auto_reconnect_of_an_imported_profile_is_allowed()
    {
        var (service, _) = Build("imported");
        var current = service.GetPolicy("wg0");

        var changed = await service.SetPolicyAsync("wg0", current with { AutoReconnect = false });

        Assert.True(changed.IsSuccess);
        Assert.False(service.GetPolicy("wg0").AutoReconnect);
    }

    [Fact]
    public async Task Renaming_an_imported_profile_is_allowed()
    {
        var (service, _) = Build("imported");

        var renamed = await service.SetDisplayName("wg0", "Home");

        Assert.True(renamed.IsSuccess);
        Assert.Equal("Home", renamed.Value);
    }

    [Fact]
    public void An_imported_profile_reports_the_dns_mode_its_configuration_implies()
    {
        var (service, _) = Build("imported", storedMode: NetworkManagerDnsMode.System);

        Assert.Equal(NetworkManagerDnsMode.Profile, service.GetPolicy("wg0").DnsMode);
        Assert.Empty(service.GetPolicy("wg0").SearchDomains);
    }

    [Fact]
    public void An_imported_profile_without_a_resolver_reports_the_system_mode()
    {
        var (service, store) = Build("imported", storedMode: NetworkManagerDnsMode.Profile);
        store.Files["wg0"] = TestData.SampleConfigText.Replace("DNS = 10.10.0.1\n", string.Empty, StringComparison.Ordinal);

        Assert.Equal(NetworkManagerDnsMode.System, service.GetPolicy("wg0").DnsMode);
    }

    [Fact]
    public void A_profile_without_a_state_entry_is_read_only()
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var state = new FakeApplicationStateStore();
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), TunnelScope.User, state);
        var configuration = TestData.SampleConfiguration();

        var saved = service.Update(configuration with
        {
            Interface = configuration.Interface with { Mtu = 1300 },
        });

        Assert.True(saved.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ProfileImportedImmutable, saved.Error.Code);
        Assert.Equal(NetworkManagerDnsMode.Profile, service.GetPolicy("wg0").DnsMode);
    }

    [Fact]
    public void A_profile_whose_state_source_is_unknown_is_read_only()
    {
        var (service, _) = Build("unknown");
        var configuration = TestData.SampleConfiguration();

        var saved = service.Update(configuration);

        Assert.True(saved.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ProfileImportedImmutable, saved.Error.Code);
    }

    [Fact]
    public void Importing_a_profile_whose_address_uses_another_prefix_is_refused()
    {
        var (service, store) = Build("created");
        store.External["/tmp/wg1.conf"] = TestData.SampleConfigText.Replace(
            "10.10.0.11/32",
            "10.10.0.11/24",
            StringComparison.Ordinal);

        var imported = service.Import("wg1", "/tmp/wg1.conf");

        Assert.True(imported.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ConfigExists, imported.Error.Code);
    }

    [Fact]
    public void Importing_a_profile_whose_address_is_already_used_is_refused()
    {
        var (service, store) = Build("created");
        store.External["/tmp/wg1.conf"] = TestData.SampleConfigText;

        var imported = service.Import("wg1", "/tmp/wg1.conf");

        Assert.True(imported.IsFailure);
        Assert.Equal(WireGuardErrorCodes.ConfigExists, imported.Error.Code);
    }

    [Fact]
    public void Importing_a_profile_with_a_distinct_address_is_allowed()
    {
        var (service, store) = Build("created");
        store.External["/tmp/wg1.conf"] = TestData.SampleConfigText.Replace(
            "10.10.0.11/32",
            "10.10.0.12/32",
            StringComparison.Ordinal);

        var imported = service.Import("wg1", "/tmp/wg1.conf");

        Assert.True(imported.IsSuccess);
    }

    [Fact]
    public async Task A_foreign_connection_keeps_its_own_policy()
    {
        var store = new FakeWireGuardConfigStore();
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("Corp", "wg0", false, ["user:alice"]));
        var state = new FakeApplicationStateStore();
        var service = new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            state,
            networkManager,
            "alice");

        var saved = await service.SetPolicyAsync(
            "Corp",
            new TunnelPolicy(AutoReconnect: true, NetworkManagerDnsMode.Split, ["corp.example"]));

        Assert.True(saved.IsSuccess);
        var policy = service.GetPolicy("Corp");
        Assert.Equal(NetworkManagerDnsMode.Split, policy.DnsMode);
        Assert.Equal(["corp.example"], policy.SearchDomains);
    }

    private static (TunnelService Service, FakeWireGuardConfigStore Store) Build(
        string source,
        NetworkManagerDnsMode storedMode = NetworkManagerDnsMode.Profile)
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var state = new FakeApplicationStateStore();
        state.State = state.State with
        {
            Tunnels =
            [
                new TunnelStateEntry
                {
                    Name = "wg0",
                    Scope = TunnelScope.User,
                    Source = source,
                    DnsMode = storedMode,
                },
            ],
        };
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), TunnelScope.User, state);
        return (service, store);
    }
}

public sealed class ProfileImmutabilityPresenterTests
{
    [Fact]
    public async Task Opening_an_imported_profile_marks_the_editor_read_only()
    {
        var (presenter, view) = Build("imported");

        await presenter.BeginEditAsync("wg0");

        Assert.NotNull(view.Editor);
        Assert.True(view.Editor!.IsReadOnly);
    }

    [Fact]
    public async Task Opening_a_created_profile_leaves_the_editor_editable()
    {
        var (presenter, view) = Build("created");

        await presenter.BeginEditAsync("wg0");

        Assert.NotNull(view.Editor);
        Assert.False(view.Editor!.IsReadOnly);
    }

    [Fact]
    public async Task The_policy_of_an_imported_profile_locks_the_dns_mode()
    {
        var (presenter, view) = Build("imported");

        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");

        Assert.NotNull(view.Policy);
        Assert.True(view.Policy!.IsDnsLocked);
    }

    [Fact]
    public async Task The_policy_of_a_created_profile_stays_editable()
    {
        var (presenter, view) = Build("created");

        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");

        Assert.NotNull(view.Policy);
        Assert.False(view.Policy!.IsDnsLocked);
    }

    private static (TunnelListPresenter Presenter, FakeTunnelView View) Build(string source)
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var state = new FakeApplicationStateStore();
        state.State = state.State with
        {
            Tunnels =
            [
                new TunnelStateEntry
                {
                    Name = "wg0",
                    Scope = TunnelScope.User,
                    Source = source,
                },
            ],
        };
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), TunnelScope.User, state);
        var view = new FakeTunnelView();
        return (new TunnelListPresenter(view, service, stateStore: state), view);
    }
}
