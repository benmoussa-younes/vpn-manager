using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

/// <summary>The quit and close confirmations: what is asked, and when the VPN is disconnected.</summary>
public sealed class QuitFlowTests
{
    [Fact]
    public async Task Closing_with_a_connected_tunnel_asks_and_can_cancel()
    {
        var view = new FakeTunnelView { CloseAnswer = false };
        var (presenter, networkManager) = await PresenterWithConnectedTunnelAsync(view);

        var close = await presenter.ConfirmCloseAsync();

        Assert.False(close);
        Assert.Equal(["wg0"], Assert.Single(view.CloseConfirmations));
        Assert.True(view.WindowShown);
        Assert.Empty(networkManager.Deactivated);
    }

    [Fact]
    public async Task Closing_disconnects_the_connected_tunnels_when_asked()
    {
        var view = new FakeTunnelView { CloseAnswer = true };
        var (presenter, networkManager) = await PresenterWithConnectedTunnelAsync(view);

        var close = await presenter.ConfirmCloseAsync();

        Assert.True(close);
        Assert.Single(view.CloseConfirmations);
        Assert.Equal(["wg0"], networkManager.Deactivated);
    }

    [Fact]
    public async Task Closing_does_not_disconnect_a_foreign_connection()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore();
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("Corp", "wg9", true, ["user:alice"]));
        var service = new TunnelService(
            store,
            new FakeWireGuardRuntimeInspector(),
            TunnelScope.User,
            networkManager: networkManager,
            networkManagerOwner: "alice");
        var presenter = new TunnelListPresenter(view, service);
        await presenter.RefreshAsync();

        var close = await presenter.ConfirmCloseAsync();

        Assert.True(close);
        Assert.Empty(view.CloseConfirmations);
        Assert.Empty(networkManager.Deactivated);
    }

    [Fact]
    public async Task Closing_with_no_connected_tunnel_exits_without_asking()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector());
        var presenter = new TunnelListPresenter(view, service);

        var close = await presenter.ConfirmCloseAsync();

        Assert.True(close);
        Assert.Empty(view.CloseConfirmations);
        Assert.False(view.WindowShown);
    }

    [Fact]
    public async Task A_failed_list_keeps_the_window_open_on_close()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore
        {
            ListError = new CoreError("config.list", "the profile list could not be read"),
        };
        store.Files["wg0"] = TestData.SampleConfigText;
        var runtime = new FakeWireGuardRuntimeInspector
        {
            NamesError = new CoreError("wg.list", "the WireGuard interfaces could not be read"),
        };
        var networkManager = new FakeNetworkManagerConnections();
        var service = new TunnelService(
            store,
            runtime,
            TunnelScope.User,
            networkManager: networkManager,
            networkManagerOwner: "alice");
        var presenter = new TunnelListPresenter(view, service);

        var close = await presenter.ConfirmCloseAsync();

        Assert.False(close);
        Assert.Contains("the profile list could not be read", view.Error, StringComparison.Ordinal);
        Assert.Empty(networkManager.Deactivated);
    }

    [Fact]
    public async Task A_failed_disconnect_keeps_the_window_open_on_close()
    {
        var view = new FakeTunnelView { CloseAnswer = true };
        var (presenter, networkManager) = await PresenterWithConnectedTunnelAsync(view);
        networkManager.ChangeError = new CoreError("nm.deactivate", "the tunnel could not be disconnected");

        var close = await presenter.ConfirmCloseAsync();

        Assert.False(close);
        Assert.Contains("the tunnel could not be disconnected", view.Error, StringComparison.Ordinal);
        Assert.Equal(["wg0"], networkManager.Deactivated);
    }

    private static async Task<(TunnelListPresenter Presenter, FakeNetworkManagerConnections NetworkManager)> PresenterWithConnectedTunnelAsync(FakeTunnelView view)
    {
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var runtime = new FakeWireGuardRuntimeInspector();
        runtime.InterfaceNames.Add("wg0");
        var networkManager = new FakeNetworkManagerConnections();
        networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", true, ["user:alice"]));
        var service = new TunnelService(
            store,
            runtime,
            TunnelScope.User,
            networkManager: networkManager,
            networkManagerOwner: "alice");
        var presenter = new TunnelListPresenter(view, service);
        await presenter.RefreshAsync();
        return (presenter, networkManager);
    }
}
