using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Core.Mvp.Services;
using VpnManager.App.Tests.Fakes;
using VpnManager.App.Views;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;

namespace VpnManager.App.Tests;

public sealed class MasterDetailIntegrationTests
{
    [Fact]
    public async Task Selecting_a_profile_loads_the_whole_pane()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, _, _) = Build();

            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            Assert.True(view.OpenEditor!.IsVisible);
            Assert.True(view.PolicyView.IsVisible);
            Assert.True(view.DisplayCardVisible);
            Assert.Equal("wg0", view.DisplayNameBox.Text);
            Assert.Equal("wg0", view.PaneTitle);
        });
    }

    [Fact]
    public async Task Cancelling_an_edit_reloads_the_stored_configuration()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, _, _) = Build();
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            view.OpenEditor!.NameBox.Text = "wg0-edited";
            Dispatcher.UIThread.RunJobs();
            presenter.CancelEditor();
            await presenter.SelectAsync("wg0");

            Assert.Equal("wg0", view.OpenEditor!.NameBox.Text);
            Assert.True(view.PolicyView.IsVisible);
        });
    }

    [Fact]
    public async Task Saving_writes_the_file_and_reloads_the_pane()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, store, _, _) = Build();
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            view.OpenEditor!.AddressesBox.Text = "10.10.0.12/32";
            Dispatcher.UIThread.RunJobs();
            view.OpenEditor!.HandleCommand("editor.save");
            await presenter.PendingOperation!;

            Assert.Contains(store.Writes, write => write.Content.Contains("10.10.0.12/32", StringComparison.Ordinal));
            Assert.True(view.OpenEditor!.IsVisible);
        });
    }

    [Fact]
    public async Task A_profile_change_applies_the_policy_on_change()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, service, _) = Build();
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            view.PolicyView.SearchBox.Text = "corp.example";
            view.PolicyView.SearchBox.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter,
            });
            await presenter.PendingOperation!;

            Assert.Equal(["corp.example"], service.GetPolicy("wg0").SearchDomains);
        });
    }

    [Fact]
    public async Task Saving_the_dirty_prompt_restores_the_previous_selection()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, store, _, host) = Build();
            host.DialogsService.SavePromptAnswer = SavePromptChoice.Save;
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;
            view.OpenEditor!.AddressesBox.Text = "10.10.0.20/32";
            Dispatcher.UIThread.RunJobs();
            store.Files["wg1"] = AppTestData.SampleConfig;
            await presenter.RefreshAsync();

            view.TunnelList.SelectedIndex = 1;
            await PumpUntilAsync(() => store.Writes.Any(write => write.Content.Contains("10.10.0.20/32", StringComparison.Ordinal)));

            Assert.Equal(0, view.TunnelList.SelectedIndex);
            Assert.Equal(1, host.DialogsService.SavePrompts);
            Assert.Empty(view.EditorErrors);
            Assert.Contains(store.Writes, write => write.Content.Contains("10.10.0.20/32", StringComparison.Ordinal));
        });
    }

    [Fact]
    public async Task The_dns_mode_selector_applies_on_change()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, service, _) = Build();
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            view.PolicyView.SearchBox.Text = "corp.example";
            view.PolicyView.ModeBox.SelectedIndex = (int)NetworkManagerDnsMode.Split;
            await PumpUntilAsync(() => service.GetPolicy("wg0").SearchDomains.Count > 0);

            var policy = service.GetPolicy("wg0");
            Assert.Equal(NetworkManagerDnsMode.Split, policy.DnsMode);
            Assert.Contains("corp.example", policy.SearchDomains);
        });
    }

    [Fact]
    public async Task A_foreign_connection_shows_the_header_but_no_editor()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, _, _) = Build(withFile: false, foreign: true);
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            Assert.False(view.OpenEditor!.IsVisible);
            Assert.False(view.PolicyView.IsVisible);
            Assert.False(view.DisplayCardVisible);
            Assert.True(view.SummaryCardVisible);
            Assert.True(view.ConnectButton.IsEnabled);
        });
    }

    [Fact]
    public async Task A_read_only_session_disables_the_editable_surface()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, _, _) = Build();
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;

            view.SetReadOnly(true);

            Assert.False(view.OpenEditor!.IsEnabled);
            Assert.False(view.PolicyView.IsEnabled);
            Assert.False(view.DisplayNameBox.IsEnabled);
            Assert.False(view.ConnectButton.IsEnabled);
        });
    }

    [Fact]
    public async Task A_new_profile_hides_the_policy_and_display_name_cards()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, _, _) = Build();
            await presenter.RefreshAsync();

            presenter.BeginCreate();

            Assert.True(view.OpenEditor!.IsVisible);
            Assert.False(view.PolicyView.IsVisible);
            Assert.False(view.DisplayCardVisible);
        });
    }

    [Fact]
    public async Task Cancelling_the_dirty_prompt_restores_the_previous_selection()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, store, _, host) = Build();
            host.DialogsService.SavePromptAnswer = SavePromptChoice.Cancel;
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;
            view.OpenEditor!.NameBox.Text = "edited";
            Dispatcher.UIThread.RunJobs();
            store.Files["wg1"] = AppTestData.SampleConfig;
            await presenter.RefreshAsync();

            view.TunnelList.SelectedIndex = 1;
            await PumpUntilAsync(() => host.DialogsService.SavePrompts == 1);

            Assert.Equal(0, view.TunnelList.SelectedIndex);
            Assert.Equal("edited", view.OpenEditor!.NameBox.Text);
        });
    }

    [Fact]
    public async Task Creating_a_profile_drops_the_connected_selection_and_its_connect_button()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (view, presenter, _, _, _) = Build();
            view.ShowTunnels([Row("wg0", "Up")], "wg0");

            Assert.Equal("wg0", view.PaneTitle);
            Assert.True(view.ConnectButton.IsVisible);
            Assert.Equal("Disconnect", view.ConnectButton.Content);

            presenter.BeginCreate();

            Assert.Equal("New tunnel", view.PaneTitle);
            Assert.False(view.ConnectButton.IsVisible);
            Assert.Equal(-1, view.TunnelList.SelectedIndex);
            Assert.True(view.OpenEditor!.IsVisible);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task The_bandwidth_card_shows_the_selected_tunnel_rates()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (view, _, _, _, _) = Build();
            view.ShowTunnels([Row("wg0", "Up")], "wg0");
            view.ShowTunnelTransfers(new Dictionary<string, TransferView>(StringComparer.Ordinal)
            {
                ["wg0"] = new TransferView("1.5 MB/s", "40 MB", "120 kB/s", "3 MB"),
            });

            var labels = Texts(view.DetailPane);
            Assert.Contains("\u2193 1.5 MB/s", labels);
            Assert.Contains("\u2191 120 kB/s", labels);
            Assert.Equal("\u2193 1.5 MB/s|\u2191 120 kB/s", view.RowTransferText("wg0"));
            return Task.CompletedTask;
        });
    }

    private static List<string> Texts(Control root)
    {
        var texts = new List<string>();
        Walk(root, texts);
        return texts;
    }

    private static void Walk(Control control, List<string> texts)
    {
        if (control is TextBlock { Text: { } text })
        {
            texts.Add(text);
        }

        switch (control)
        {
            case Panel panel:
                foreach (var child in panel.Children)
                {
                    Walk(child, texts);
                }

                break;
            case Decorator { Child: { } decorated }:
                Walk(decorated, texts);
                break;
            case ContentControl { Content: Control content }:
                Walk(content, texts);
                break;
        }
    }

    [Fact]
    public async Task Selecting_then_switching_profiles_does_not_ask_to_save()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, store, _, host) = Build();
            store.Files["wg1"] = AppTestData.SampleConfig;
            var window = new Window { Width = 1400, Height = 800, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await presenter.RefreshAsync();

            var changes = 0;
            view.OpenEditor!.Changed += () => changes++;
            Select(view, 0);
            await presenter.PendingOperation!;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, changes);
            Assert.False(host.Snapshot!.IsDirty, "a fresh selection must not be dirty");

            Select(view, 1);
            await PumpUntilAsync(() => view.PaneTitle == "wg1");
            Assert.Equal(0, host.DialogsService.SavePrompts);

            window.Close();
        });
    }

    [Fact]
    public async Task A_narrow_window_stacks_the_peers_under_the_form()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var (view, presenter, _, _, _) = Build();
            var window = new Window { Width = 720, Height = 700, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await presenter.RefreshAsync();
            Select(view, 0);
            await presenter.PendingOperation!;
            window.Measure(new Size(720, 700));
            window.Arrange(new Rect(0, 0, 720, 700));
            Dispatcher.UIThread.RunJobs();

            var editor = view.OpenEditor!;
            var formTop = editor.TranslatePoint(new Point(0, 0), view.DetailPane)!.Value;
            var formBottom = formTop.Y + editor.Bounds.Height;
            var peers = editor.PeersSection.TranslatePoint(new Point(0, 0), view.DetailPane)!.Value;

            Assert.True(peers.Y >= formBottom, $"peers start at {peers.Y}, the form ends at {formBottom}");

            window.Close();
        });
    }

    [Fact]
    public async Task The_pane_fills_the_window_and_the_new_tunnel_form_is_wide()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var (view, presenter, _, _, _) = Build();
            var window = new Window { Width = 1600, Height = 900, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            presenter.BeginCreate();
            Dispatcher.UIThread.RunJobs();
            window.Measure(new Size(1600, 900));
            window.Arrange(new Rect(0, 0, 1600, 900));
            Dispatcher.UIThread.RunJobs();

            Assert.True(
                view.OpenEditor!.Bounds.Width >= 620,
                $"the form column is {view.OpenEditor.Bounds.Width} px wide");
            Assert.True(
                view.OpenEditor.PeersSection.Bounds.Width >= 500,
                $"the peers column is {view.OpenEditor.PeersSection.Bounds.Width} px wide");

            window.Close();
            return Task.CompletedTask;
        });
    }

    private static void Select(TunnelListView view, int index)
    {
        view.TunnelList.SelectedIndex = index;
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task PumpUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 5000; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition())
            {
                return;
            }

            await Task.Yield();
        }
    }

    private static (TunnelListView View, TunnelListPresenter Presenter, FakeConfigStore Store, TunnelService Service, FakeApplicationHost Host) Build(
        bool withFile = true,
        bool foreign = false)
    {
        var store = new FakeConfigStore();
        if (withFile)
        {
            store.Files["wg0"] = AppTestData.SampleConfig;
        }

        var networkManager = new FakeNetworkManager();
        if (foreign)
        {
            networkManager.Connections.Add(new NetworkManagerConnection("Corp", "wg0", false, ["user:alice"]));
        }

        var state = new FakeStateStore();
        if (withFile)
        {
            state.SeedCreated("wg0");
        }

        var service = new TunnelService(
            store,
            new FakeRuntimeInspector(),
            TunnelScope.User,
            state,
            networkManager,
            "alice",
            importDirectory: Path.Combine(Path.GetTempPath(), "vpn-manager-pane-tests", Guid.NewGuid().ToString("N")));
        var view = new TunnelListView();
        var host = new FakeApplicationHost();
        view.AttachHost(host);
        var presenter = new TunnelListPresenter(view, service);
        return (view, presenter, store, service, host);
    }

    private static TunnelListItem Row(string name, string state) =>
        new(name, state, "1 peer", "configured", null);
}
