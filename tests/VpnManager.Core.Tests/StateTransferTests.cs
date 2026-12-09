// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using VpnManager.Core.Model;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

/// <summary>The presenter owns the state-transfer decision and the reload.</summary>
public sealed class StateTransferTests
{
    [Fact]
    public async Task Restoring_the_state_saves_it_and_reloads_the_tunnel_list()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var stateStore = new FakeApplicationStateStore();
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), TunnelScope.User, stateStore);
        var presenter = new TunnelListPresenter(view, service, stateStore: stateStore);

        await presenter.RefreshAsync();
        var savesBefore = stateStore.Saves;
        view.RequestStateRestore("/tmp/vpn-manager-state.json");
        await presenter.PendingOperation!;

        Assert.True(stateStore.Saves > savesBefore);
        Assert.Contains(view.Toasts, toast => toast.Contains("State restored", StringComparison.Ordinal));
        Assert.Contains(view.Tunnels, row => row.Name == "wg0");
    }

    [Fact]
    public void Backing_up_the_state_reports_success()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore();
        var stateStore = new FakeApplicationStateStore();
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), TunnelScope.User, stateStore);
        var presenter = new TunnelListPresenter(view, service, stateStore: stateStore);

        view.RequestStateBackup("/tmp/vpn-manager-state.json");

        Assert.Equal(1, stateStore.Exports);
        Assert.Contains(view.Toasts, toast => toast.Contains("State backed up", StringComparison.Ordinal));
    }
}
