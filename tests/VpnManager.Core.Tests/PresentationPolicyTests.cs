// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Services;
using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

/// <summary>The presenter owns the view decisions: toggle, read-only, dirty forms and the journal.</summary>
public sealed class PresentationPolicyTests
{
    [Fact]
    public async Task Toggling_a_down_tunnel_starts_it()
    {
        var (view, presenter, networkManager, _) = Build();
        await presenter.RefreshAsync();

        view.RequestToggle("wg0");
        await presenter.PendingOperation!;

        Assert.Equal(["wg0"], networkManager.Activated);
        Assert.Empty(networkManager.Deactivated);
    }

    [Fact]
    public async Task Toggling_an_up_tunnel_stops_it()
    {
        var (view, presenter, networkManager, _) = Build(active: true);
        await presenter.RefreshAsync();

        view.RequestToggle("wg0");
        await presenter.PendingOperation!;

        Assert.Equal(["wg0"], networkManager.Deactivated);
        Assert.Empty(networkManager.Activated);
    }

    [Fact]
    public async Task A_read_only_toggle_reports_the_service_error()
    {
        var (view, presenter, networkManager, _) = Build(readOnly: true);
        await presenter.RefreshAsync();

        view.RequestToggle("wg0");
        await presenter.PendingOperation!;

        Assert.Contains("read-only", view.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(networkManager.Activated);
    }

    [Fact]
    public async Task A_dirty_selection_with_cancel_restores_the_previous()
    {
        var (view, presenter, _, _) = Build();
        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");
        view.IsDirty = true;
        view.SavePromptAnswer = SavePromptChoice.Cancel;

        await presenter.SelectAsync("wg1");

        Assert.Equal("wg0", presenter.SelectedTunnel);
        Assert.Equal("wg0", view.RestoredSelection);
        Assert.Equal("wg0", view.Editor?.Name);
    }

    [Fact]
    public async Task A_dirty_selection_with_discard_loads_the_next()
    {
        var (view, presenter, _, _) = Build();
        await presenter.RefreshAsync();
        await presenter.SelectAsync("wg0");
        view.IsDirty = true;
        view.SavePromptAnswer = SavePromptChoice.Discard;

        await presenter.SelectAsync("wg1");

        Assert.Equal("wg1", presenter.SelectedTunnel);
        Assert.Null(view.RestoredSelection);
        Assert.Equal("wg1", view.Editor?.Name);
    }

    [Fact]
    public async Task A_failed_refresh_keeps_the_previous_list()
    {
        var (view, presenter, _, _) = Build();
        await presenter.RefreshAsync();
        var before = view.Tunnels.Count;

        var (store, runtime) = FailingList();
        var service = new TunnelService(store, runtime, TunnelScope.User);
        var failing = new TunnelListPresenter(view, service);

        await failing.RefreshAsync();

        Assert.Equal(before, view.Tunnels.Count);
        Assert.Contains("the profile list could not be read", view.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_rename_keeps_the_old_display_name()
    {
        var (view, presenter, networkManager, _) = Build();
        networkManager.IdChangeError = new CoreError("nm.rename", "the rename was refused");
        await presenter.RefreshAsync();

        view.SubmitRename(new TunnelRenameInput("wg0", "Work"));
        await presenter.PendingOperation!;

        Assert.Contains("the rename was refused", view.Error, StringComparison.Ordinal);
        Assert.Equal("wg0", Assert.Single(view.Tunnels, row => row.Name == "wg0").ShownName);
    }

    [Fact]
    public async Task Connecting_is_journaled()
    {
        var journal = new FakeOperationJournal();
        var (_, presenter, _, _) = Build(journal: journal);

        await presenter.StartAsync("wg0");

        Assert.Contains(
            journal.Entries,
            entry => entry.Operation == "tunnel.up" && entry.Message.Contains("connected wg0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Disconnecting_is_journaled()
    {
        var journal = new FakeOperationJournal();
        var (_, presenter, _, _) = Build(active: true, journal: journal);

        await presenter.StopAsync("wg0");

        Assert.Contains(
            journal.Entries,
            entry => entry.Operation == "tunnel.down" && entry.Message.Contains("disconnected wg0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Renaming_is_journaled()
    {
        var journal = new FakeOperationJournal();
        var (view, presenter, _, _) = Build(journal: journal);
        await presenter.RefreshAsync();

        view.SubmitRename(new TunnelRenameInput("wg0", "Work"));
        await presenter.PendingOperation!;

        Assert.Contains(
            journal.Entries,
            entry => entry.Operation == "tunnel.rename");
    }

    [Fact]
    public async Task Applying_a_policy_is_journaled()
    {
        var journal = new FakeOperationJournal();
        var (view, presenter, _, state) = Build(journal: journal);
        await presenter.RefreshAsync();

        view.RaisePolicySubmitted(new TunnelPolicyInput("wg0", true, NetworkManagerDnsMode.Profile, []));
        await presenter.PendingOperation!;

        Assert.Contains(journal.Entries, entry => entry.Operation == "tunnel.policy");
        Assert.True(state.State.Tunnels.Single(entry => entry.Name == "wg0").AutoReconnect);
    }

    [Fact]
    public async Task Saving_a_profile_is_journaled()
    {
        var journal = new FakeOperationJournal();
        var (_, presenter, _, _) = Build(journal: journal);
        presenter.BeginCreate();

        await presenter.SaveAsync(new EditorInput(
            "wg0",
            TestData.InterfacePrivateKey,
            "10.10.0.3/32",
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            TunnelRoutingMode.Full,
            []));

        Assert.Contains(journal.Entries, entry => entry.Operation == "tunnel.save");
    }

    private static (FakeTunnelView View, TunnelListPresenter Presenter, FakeNetworkManagerConnections NetworkManager, FakeApplicationStateStore State) Build(
        bool active = false,
        bool readOnly = false,
        FakeOperationJournal? journal = null)
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        store.Files["wg1"] = TestData.SampleConfigText;
        var runtime = new FakeWireGuardRuntimeInspector();
        if (active)
        {
            runtime.InterfaceNames.Add("wg0");
        }

        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", active, ["user:alice"]));
        networkManager.Connections.Add(new NetworkManagerConnection("wg1", "wg1", false, ["user:alice"]));
        var state = new FakeApplicationStateStore();
        var service = new TunnelService(
            store,
            runtime,
            TunnelScope.User,
            state,
            networkManager,
            "alice",
            readOnly: readOnly);
        var view = new FakeTunnelView();
        var presenter = new TunnelListPresenter(view, service, journal: journal, stateStore: state);
        return (view, presenter, networkManager, state);
    }

    private static (FakeWireGuardConfigStore Store, FakeWireGuardRuntimeInspector Runtime) FailingList()
    {
        var store = new FakeWireGuardConfigStore
        {
            ListError = new CoreError("config.list", "the profile list could not be read"),
        };
        var runtime = new FakeWireGuardRuntimeInspector
        {
            NamesError = new CoreError("wg.list", "the interfaces could not be read"),
        };
        return (store, runtime);
    }
}
