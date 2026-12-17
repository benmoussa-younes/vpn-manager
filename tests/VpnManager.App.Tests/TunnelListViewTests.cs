using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Core.Mvp.Services;
using VpnManager.App.Controls;
using VpnManager.App.Tests.Fakes;
using VpnManager.App.Views;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;

namespace VpnManager.App.Tests;

public sealed class TunnelListViewTests
{
    [Fact]
    public async Task The_sidebar_lists_rows_and_the_toolbar_is_gone()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowTunnels([Row("wg0", "Up")], "wg0");

            Assert.Single(view.TunnelList.Items);
            Assert.NotNull(host.Snapshot);
            Assert.Empty(host.Snapshot!.Commands.Commands);
        });
    }

    [Fact]
    public async Task Importing_asks_for_the_names_and_the_file_removal()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            host.DialogsService.Confirm = ConfirmResult.Cancel;

            var choice = await view.ConfirmImportAsync(
                new ImportDefaults("/tmp/test-secure-core-IS-FR-3.conf", "test-secure-cor", "test-secure-core-IS-FR-3"));

            Assert.NotNull(choice);
            Assert.Equal("test-secure-cor", choice!.TunnelName);
            Assert.Equal("test-secure-core-IS-FR-3", choice.DisplayName);
            Assert.False(choice.RemoveSource);
            Assert.Single(host.DialogsService.Requests);
        });
    }

    [Fact]
    public async Task A_dns_leak_warning_is_a_persistent_banner()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowDnsLeakWarning("The tunnel carries every packet, but the resolver stays outside it.");

            var banner = Assert.Single(host.NotificationsService.Banners);
            Assert.Equal(MessageSeverity.Warning, banner.Severity);

            view.ShowDnsLeakWarning(null);

            Assert.Empty(host.NotificationsService.Banners);
        });
    }

    [Fact]
    public async Task The_sidebar_actions_are_icons_with_a_tooltip_and_a_name()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            Assert.IsType<global::Avalonia.Controls.Shapes.Path>(view.NewButton.Content);
            Assert.IsType<global::Avalonia.Controls.Shapes.Path>(view.RefreshButton.Content);
            Assert.Equal("New tunnel", ToolTip.GetTip(view.NewButton));
            Assert.Equal("New tunnel", AutomationProperties.GetName(view.NewButton));
            Assert.Equal("Refresh the list", AutomationProperties.GetName(view.RefreshButton));
        });
    }

    [Fact]
    public async Task Importing_reprompts_until_the_interface_name_is_usable()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            host.DialogsService.Confirm = ConfirmResult.Cancel;
            host.PromptsService.Answers.Enqueue("Secure Core");
            host.PromptsService.Answers.Enqueue("secure-core");
            host.PromptsService.Answers.Enqueue("Secure Core");

            var choice = await view.ConfirmImportAsync(new ImportDefaults("/tmp/x.conf", "x", "x"));

            Assert.NotNull(choice);
            Assert.Equal("secure-core", choice!.TunnelName);
            Assert.Equal("Secure Core", choice.DisplayName);
            Assert.Equal(3, host.PromptsService.Prompts);
        });
    }

    [Fact]
    public async Task The_selected_tunnel_feeds_the_bandwidth_graph()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowTunnels([Row("wg0", "Up")], "wg0");

            view.ShowTunnelTransfers(new Dictionary<string, TransferView>(StringComparer.Ordinal)
            {
                ["wg0"] = new("1.0 KB/s", "2.0 KB", "3.0 KB/s", "4.0 KB", 1000, 3000),
            });

            Assert.Equal(1, view.Bandwidth.SampleCount);
        });
    }

    [Fact]
    public async Task The_connect_action_keeps_the_row_for_a_foreign_connection()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowTunnels([Row("corp", "Up")], "corp");
            view.HideEditor();

            Assert.True(view.ActionRow.IsVisible);
            Assert.True(view.ConnectButton.IsVisible);
            Assert.True(view.ConnectButton.Parent is Control { IsVisible: true });
            Assert.Equal("Disconnect", view.ConnectButton.Content);
        });
    }

    [Fact]
    public async Task The_bandwidth_graph_renders_with_zero_one_and_two_samples()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var graph = new BandwidthGraph { Width = 120, Height = 40 };
            graph.Measure(new Size(120, 40));
            graph.Arrange(new Rect(0, 0, 120, 40));
            using var bitmap = new RenderTargetBitmap(new PixelSize(120, 40));

            Assert.Equal(1, graph.Maximum);

            bitmap.Render(graph);
            graph.Sample(0, 0);
            Assert.Equal(1, graph.Maximum);
            bitmap.Render(graph);

            graph.Sample(2000, 500);
            Assert.Equal(2000, graph.Maximum);
            bitmap.Render(graph);

            graph.Sample(0, 4000);
            Assert.Equal(4000, graph.Maximum);
            bitmap.Render(graph);

            Assert.Equal(3, graph.SampleCount);
        });
    }

    [Fact]
    public async Task The_bandwidth_card_says_not_connected_for_a_down_tunnel()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowTunnels([Row("wg0", "Down")], "wg0");

            view.ShowTunnelTransfers(new Dictionary<string, TransferView>(StringComparer.Ordinal)
            {
                ["wg0"] = new("0 B/s", "0 B", "0 B/s", "0 B", 0, 0),
            });

            Assert.Equal(0, view.Bandwidth.SampleCount);
            Assert.Equal("Not connected|", view.BandwidthSummary);
        });
    }

    [Fact]
    public async Task The_imported_editor_is_read_only()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowEditor(Snapshot() with { IsReadOnly = true });

            Assert.False(view.OpenEditor!.IsEnabled);
            Assert.False(view.SaveButton.IsVisible);
            Assert.False(view.CancelButton.IsVisible);
            Assert.True(view.DisplayNameBox.IsEnabled);
        });
    }

    [Fact]
    public async Task The_created_editor_stays_editable()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowEditor(Snapshot());

            Assert.True(view.OpenEditor!.IsEnabled);
            Assert.True(view.SaveButton.IsVisible);
            Assert.True(view.CancelButton.IsVisible);
        });
    }

    [Fact]
    public async Task The_imported_policy_locks_the_dns_mode()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowPolicy(new TunnelPolicySnapshot("wg0", true, NetworkManagerDnsMode.Profile, [])
            {
                IsDnsLocked = true,
            });

            Assert.False(view.PolicyView.ModeBox.IsEnabled);
            Assert.False(view.PolicyView.SearchBox.IsEnabled);
            Assert.True(view.PolicyView.ReconnectBox.IsEnabled);
        });
    }

    [Fact]
    public async Task The_pane_actions_sit_in_one_row()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowTunnels([Row("wg0", "Down")], "wg0");
            view.ShowEditor(Snapshot());

            Assert.True(view.ActionRow.IsVisible);

            var labels = view.ActionRow.GetVisualDescendants()
                .OfType<Button>()
                .Select(button => button.Content as string)
                .ToArray();

            Assert.Equal(["Export", "Delete", "Connect", "Cancel", "Save"], labels);
        });
    }

    [Fact]
    public async Task Selecting_a_profile_raises_the_selection_and_fills_the_pane_header()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            var selected = new List<string>();
            view.TunnelSelected += name => selected.Add(name);
            view.ShowTunnels([Row("wg0", "Up"), Row("wg1", "Down")], null);

            view.TunnelList.SelectedIndex = 0;

            Assert.Equal(["wg0"], selected);
            Assert.Equal("wg0", view.PaneTitle);
            Assert.Equal("wg0", host.Snapshot!.Subtitle);
            Assert.Equal("Disconnect", view.ConnectButton.Content);
        });
    }

    [Fact]
    public async Task The_editor_is_embedded_in_the_pane_instead_of_a_new_page()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowEditor(Snapshot());

            Assert.NotNull(view.OpenEditor);
            Assert.True(view.OpenEditor!.IsVisible);
            Assert.Empty(host.NavigationService.Pushed);
        });
    }

    [Fact]
    public async Task The_policy_card_is_embedded_and_applies_on_change()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            var applied = new List<TunnelPolicyInput>();
            view.PolicySubmitted += input => applied.Add(input);
            view.ShowTunnels([Row("wg0", "Up")], "wg0");

            view.ShowPolicy(new TunnelPolicySnapshot("wg0", AutoReconnect: true, NetworkManagerDnsMode.Profile, []));
            view.PolicyView.ReconnectBox.IsChecked = false;

            Assert.True(view.PolicyView.IsVisible);
            Assert.Empty(host.NavigationService.Pushed);
            Assert.Contains(applied, input => !input.AutoReconnect);
        });
    }

    [Fact]
    public async Task The_display_name_commits_inline()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            var renamed = new List<TunnelRenameInput>();
            view.RenameSubmitted += input => renamed.Add(input);
            view.ShowTunnels([Row("wg0", "Up")], "wg0");
            view.ShowEditor(Snapshot());

            view.ShowRename(new TunnelRenameSnapshot("wg0", "wg0"));
            view.DisplayNameBox.Text = "Home";
            view.DisplayNameBox.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter,
            });

            Assert.Equal("Home", Assert.Single(renamed).DisplayName);
            Assert.Empty(host.NavigationService.Pushed);
        });
    }

    [Fact]
    public async Task An_unsaved_form_selection_raises_the_selection_intent()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowTunnels([Row("wg0", "Up"), Row("wg1", "Down")], "wg0");
            view.ShowEditor(Snapshot());
            view.OpenEditor!.NameBox.Text = "wg0-edited";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            string? selected = null;
            view.TunnelSelected += name => selected = name;

            view.TunnelList.SelectedIndex = 1;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.Equal("wg1", selected);
            Assert.Equal(0, host.DialogsService.SavePrompts);
        });
    }

    [Fact]
    public async Task Refresh_and_drop_raise_the_semantic_events()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            var refreshed = 0;
            var imported = new List<string>();
            view.RefreshRequested += () => refreshed++;
            view.ImportRequested += path => imported.Add(path);

            view.HandleCommand("refresh");
            view.HandleDrop(["/tmp/a.conf", "/tmp/not-a-profile.txt"]);

            Assert.Equal(1, refreshed);
            Assert.Equal(["/tmp/a.conf", "/tmp/not-a-profile.txt"], imported);
        });
    }

    [Fact]
    public async Task The_delete_command_asks_before_raising_the_intent()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            host.DialogsService.Confirm = ConfirmResult.Accept;
            var view = new TunnelListView();
            view.AttachHost(host);
            var deleted = new List<string>();
            view.DeleteRequested += name => deleted.Add(name);
            view.ShowTunnels([Row("wg0", "Down")], "wg0");

            view.HandleCommand("delete");
            await Task.Yield();

            Assert.Equal(["wg0"], deleted);
            Assert.Single(host.DialogsService.Requests);
        });
    }

    [Fact]
    public async Task A_cancelled_delete_raises_nothing()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            host.DialogsService.Confirm = ConfirmResult.Cancel;
            var view = new TunnelListView();
            view.AttachHost(host);
            var deleted = 0;
            view.DeleteRequested += _ => deleted++;
            view.ShowTunnels([Row("wg0", "Down")], "wg0");

            view.HandleCommand("delete");
            await Task.Yield();

            Assert.Equal(0, deleted);
        });
    }

    [Fact]
    public async Task The_export_command_raises_the_picker_path()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            host.FilesService.Save = "/tmp/exported.conf";
            var view = new TunnelListView();
            view.AttachHost(host);
            var exported = new List<string>();
            view.ExportRequested += path => exported.Add(path);
            view.ShowTunnels([Row("wg0", "Down")], "wg0");

            view.HandleCommand("export");
            await Task.Yield();

            Assert.Equal(["/tmp/exported.conf"], exported);
        });
    }

    [Fact]
    public async Task The_paste_command_reads_the_clipboard()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            host.ClipboardService.Text = "[Interface]\nAddress = 10.9.0.2/32\n";
            var view = new TunnelListView();
            view.AttachHost(host);
            string? pasted = null;
            view.ProfileTextPasted += text => pasted = text;

            view.HandleCommand("paste");
            await Task.Yield();

            Assert.NotNull(pasted);
            Assert.Contains("10.9.0.2/32", pasted, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task The_empty_state_offers_an_import_action()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            host.FilesService.Open = ["/tmp/a.conf"];
            var view = new TunnelListView();
            view.AttachHost(host);
            var imported = new List<string>();
            view.ImportRequested += path => imported.Add(path);

            view.ShowTunnels([], null);

            Assert.Equal("Import a profile\u2026", view.EmptyStateView.ActionLabel);
            var panel = Assert.IsType<StackPanel>(view.EmptyStateView.Content);
            Assert.Single(panel.Children.OfType<Button>()).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Yield();
            Assert.Equal(["/tmp/a.conf"], imported);
        });
    }

    [Fact]
    public async Task The_empty_state_asks_to_select_a_profile_when_profiles_exist()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowTunnels([Row("wg0", "Up")], null);

            Assert.Equal("No tunnel selected", view.EmptyStateView.Heading);
            Assert.Contains("sidebar", view.EmptyStateView.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(string.Empty, view.EmptyStateView.ActionLabel);
            Assert.True(view.EmptyStateView.IsVisible);
        });
    }

    [Fact]
    public async Task Rows_carry_an_automation_name()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowTunnels([Row("wg0", "Up")], "wg0");

            var row = Assert.IsAssignableFrom<Control>(Assert.Single(view.TunnelList.Items));
            Assert.Equal("wg0, Up", AutomationProperties.GetName(row));
        });
    }

    [Fact]
    public void The_product_options_are_a_ten_second_top_toast_and_a_dismissible_banner()
    {
        var options = ShellWindow.ProductNotificationOptions;

        Assert.Equal(TimeSpan.FromSeconds(10), options.ToastDuration);
        Assert.Equal(NotificationPlacement.TopCenter, options.ToastPlacement);
        Assert.True(options.IsToastStretched);
        Assert.True(options.IsBannerDismissible);
    }

    [Fact]
    public async Task An_error_replaces_the_dns_warning_and_clears_back_to_it()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowDnsLeakWarning("the mesh resolver sits outside the tunnel");
            view.SetError("nmcli failed with exit code 4");

            Assert.Equal("nmcli failed with exit code 4", Assert.Single(host.NotificationsService.Banners).Message);

            view.SetError(null);

            Assert.Equal("the mesh resolver sits outside the tunnel", Assert.Single(host.NotificationsService.Banners).Message);
        });
    }

    [Fact]
    public async Task A_dismissed_banner_stays_dismissed_after_a_publish()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.ShowDnsLeakWarning("the mesh resolver sits outside the tunnel");
            host.NotificationsService.DismissBanner();
            view.Publish();

            Assert.Empty(host.NotificationsService.Banners);
        });
    }

    [Fact]
    public async Task An_error_is_shown_as_a_banner_and_cleared_by_the_next_success()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            view.SetError("nmcli failed with exit code 4");

            var banner = Assert.Single(host.NotificationsService.Banners);
            Assert.Equal(MessageSeverity.Error, banner.Severity);
            Assert.Contains("nmcli failed", banner.Message, StringComparison.Ordinal);
            Assert.Empty(host.NotificationsService.Toasts);

            view.SetError(null);

            Assert.Empty(host.NotificationsService.Banners);
        });
    }

    [Fact]
    public async Task Closing_asks_to_disconnect_when_the_tunnel_is_up()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            host.DialogsService.Confirm = ConfirmResult.Accept;
            Assert.True(await view.ConfirmCloseAsync(["wg0"]));
            var request = Assert.Single(host.DialogsService.Requests);
            Assert.Contains("disconnect", request.Body, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(string.Empty, request.AlternativeLabel);
        });
    }

    [Fact]
    public async Task Closing_can_stay_open_when_the_disconnect_is_refused()
    {
        await HeadlessTestSession.RunAsync(async () =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);

            host.DialogsService.Confirm = ConfirmResult.Alternative;
            Assert.False(await view.ConfirmCloseAsync(["wg0"]));
        });
    }

    [Fact]
    public async Task The_toggle_command_raises_the_toggle_intent()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowTunnels([Row("wg0", "Up")], "wg0");
            string? toggled = null;
            view.ToggleRequested += name => toggled = name;

            view.HandleCommand("toggle");

            Assert.Equal("wg0", toggled);
        });
    }

    [Fact]
    public async Task The_paste_command_raises_the_pasted_profile()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            host.ClipboardService.Text = AppTestData.SampleConfig;
            string? pasted = null;
            view.ProfileTextPasted += text => pasted = text;

            view.HandleCommand("paste");

            Assert.Equal(AppTestData.SampleConfig, pasted);
        });
    }

    [Fact]
    public async Task The_export_command_raises_the_export_path()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowTunnels([Row("wg0", "Up")], "wg0");
            host.FilesService.Save = "/tmp/exported.conf";
            string? exported = null;
            view.ExportRequested += path => exported = path;

            view.HandleCommand("export");

            Assert.Equal("/tmp/exported.conf", exported);
        });
    }

    [Fact]
    public async Task The_editor_add_peer_command_raises_the_intent()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowEditor(Snapshot());
            var added = 0;
            view.EditorPeerAddRequested += () => added++;

            view.HandleCommand("editor.addPeer");

            Assert.Equal(1, added);
        });
    }

    [Fact]
    public async Task The_editor_generate_command_raises_the_intent()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var host = new FakeApplicationHost();
            var view = new TunnelListView();
            view.AttachHost(host);
            view.ShowEditor(Snapshot());
            var generated = 0;
            view.EditorKeyPairRequested += () => generated++;

            view.HandleCommand("editor.generate");

            Assert.Equal(1, generated);
        });
    }

    private static EditorSnapshot Snapshot() => new(
        "Edit tunnel",
        IsNew: false,
        Name: "wg0",
        NameEditable: false,
        Addresses: "10.2.0.2/32",
        Dns: "10.2.0.1",
        ListenPort: string.Empty,
        Mtu: string.Empty,
        Table: string.Empty,
        RoutingMode: TunnelRoutingMode.Full,
        HasPrivateKey: true,
        PublicKey: "derived",
        Peers: []);

    private static TunnelListItem Row(string name, string state) =>
        new(name, state, "1 peer", "configured", null);
}
