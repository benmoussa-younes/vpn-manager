using VpnManager.App.Views;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;

namespace VpnManager.App.Tests;

public sealed class PolicyViewTests
{
    [Fact]
    public async Task The_policy_page_loads_reads_and_submits_every_field()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new TunnelPolicyView();
            view.Load(new TunnelPolicySnapshot("wg0", AutoReconnect: false, NetworkManagerDnsMode.Split, ["corp.example"]));

            Assert.Equal("wg0", view.TunnelName);
            Assert.False(view.ReconnectBox.IsChecked);
            Assert.Equal((int)NetworkManagerDnsMode.Split, view.ModeBox.SelectedIndex);
            Assert.Equal("corp.example", view.SearchBox.Text);
            Assert.True(view.SearchBox.IsEnabled);

            view.ReconnectBox.IsChecked = true;
            view.ModeBox.SelectedIndex = (int)NetworkManagerDnsMode.Profile;
            view.SearchBox.Text = "a.example, b.example; c.example";

            var input = view.ReadInput();

            Assert.True(input.AutoReconnect);
            Assert.Equal(NetworkManagerDnsMode.Profile, input.DnsMode);
            Assert.Equal(["a.example", "b.example", "c.example"], input.SearchDomains);
        });
    }

    [Fact]
    public async Task The_search_domains_are_enabled_only_for_split_dns()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new TunnelPolicyView();
            view.Load(new TunnelPolicySnapshot("wg0", AutoReconnect: true, NetworkManagerDnsMode.Profile, []));

            Assert.False(view.SearchBox.IsEnabled);

            view.ModeBox.SelectedIndex = (int)NetworkManagerDnsMode.Split;
            Assert.True(view.SearchBox.IsEnabled);

            view.ModeBox.SelectedIndex = (int)NetworkManagerDnsMode.System;
            Assert.False(view.SearchBox.IsEnabled);
        });
    }

    [Fact]
    public async Task The_policy_page_raises_save()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new TunnelPolicyView();
            view.Load(new TunnelPolicySnapshot("wg0", AutoReconnect: true, NetworkManagerDnsMode.Profile, []));
            TunnelPolicyInput? saved = null;
            view.SaveRequested += input => saved = input;

            Assert.True(view.HandleCommand("policy.save"));
            Assert.NotNull(saved);
            Assert.Equal("wg0", saved.Name);
        });
    }

    [Fact]
    public async Task The_policy_page_raises_cancel()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new TunnelPolicyView();
            view.Load(new TunnelPolicySnapshot("wg0", AutoReconnect: true, NetworkManagerDnsMode.Profile, []));
            var cancelled = false;
            view.CancelRequested += () => cancelled = true;

            Assert.True(view.HandleCommand("policy.cancel"));
            Assert.True(cancelled);
        });
    }

    [Fact]
    public async Task An_unknown_policy_command_is_ignored()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new TunnelPolicyView();
            view.Load(new TunnelPolicySnapshot("wg0", AutoReconnect: true, NetworkManagerDnsMode.Profile, []));

            Assert.False(view.HandleCommand("policy.nothing"));
        });
    }
}
