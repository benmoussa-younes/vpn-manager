using Core.Diagnostics;
using Core.Results;
using VpnManager.App.Cli;
using VpnManager.App.Tests.Fakes;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Services;
using VpnManager.Core.State;

namespace VpnManager.App.Tests;

public sealed class CliRunnerTests
{
    [Fact]
    public async Task Status_json_lists_the_profile_and_its_policy()
    {
        var (runner, _, _, _) = CreateRunner(withConnection: false);
        using var output = new StringWriter();

        var code = await runner.RunAsync(new CliOptions(CliCommand.Status, Json: true), output, TextWriter.Null);

        Assert.Equal(0, code);
        var json = output.ToString();
        Assert.Contains("\"name\": \"wg0\"", json, StringComparison.Ordinal);
        Assert.Contains("\"autoReconnect\": true", json, StringComparison.Ordinal);
        Assert.Contains("\"dnsMode\": \"Profile\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Policy_persists_and_applies_to_the_owned_connection()
    {
        var (runner, _, networkManager, state) = CreateRunner(withConnection: true);
        using var output = new StringWriter();

        var code = await runner.RunAsync(
            CliOptions.Parse(["--policy", "wg0", "--auto-reconnect", "off", "--dns-mode", "split", "--dns-search", "corp.example"]),
            output,
            TextWriter.Null);

        Assert.Equal(0, code);
        Assert.False(state.State.Tunnels.Single(entry => entry.Name == "wg0").AutoReconnect);
        Assert.Equal(NetworkManagerDnsMode.Split, state.State.Tunnels.Single(entry => entry.Name == "wg0").DnsMode);
        Assert.Equal(("wg0", false, 0), Assert.Single(networkManager.AutoConnectChanges));
        var dns = Assert.Single(networkManager.DnsChanges);
        Assert.Contains("corp.example", dns.Search);
    }

    [Fact]
    public async Task An_explicit_empty_search_list_clears_the_stored_domains()
    {
        var (runner, _, networkManager, state) = CreateRunner(withConnection: true);
        state.State = new ApplicationState
        {
            Tunnels =
            [
                new TunnelStateEntry
                {
                    Name = "wg0",
                    Scope = TunnelScope.User,
                    Source = "Configuration",
                    AutoReconnect = true,
                    DnsMode = NetworkManagerDnsMode.Split,
                    DnsSearchDomains = ["corp.example"],
                },
            ],
        };
        using var output = new StringWriter();

        var code = await runner.RunAsync(
            CliOptions.Parse(["--policy", "wg0", "--dns-mode", "profile", "--dns-search", string.Empty]),
            output,
            TextWriter.Null);

        Assert.Equal(0, code);
        Assert.Empty(state.State.Tunnels.Single(entry => entry.Name == "wg0").DnsSearchDomains);
        Assert.Empty(networkManager.DnsChanges);
        Assert.Single(networkManager.AutoConnectChanges);
    }

    [Fact]
    public async Task Connecting_uses_the_network_manager_seam()
    {
        var (runner, _, networkManager, _) = CreateRunner(withConnection: true);

        using var output = new StringWriter();
        Assert.Equal(0, await runner.RunAsync(CliOptions.Parse(["--connect", "wg0"]), output, TextWriter.Null));
        Assert.Equal("wg0", Assert.Single(networkManager.Activated));
        Assert.Equal(("wg0", true, 0), networkManager.AutoConnectChanges[0]);
    }

    [Fact]
    public async Task Disconnecting_uses_the_network_manager_seam()
    {
        var (runner, _, networkManager, _) = CreateRunner(withConnection: true);

        using var output = new StringWriter();
        Assert.Equal(0, await runner.RunAsync(CliOptions.Parse(["--disconnect", "wg0"]), output, TextWriter.Null));
        Assert.Equal("wg0", Assert.Single(networkManager.Deactivated));
        Assert.Equal(("wg0", false, 0), networkManager.AutoConnectChanges[^1]);
    }

    [Fact]
    public async Task Fix_sysctl_uses_the_root_action_seam()
    {
        var (runner, rootActions, _, _) = CreateRunner(withConnection: false, rootAvailable: true);
        using var output = new StringWriter();

        var code = await runner.RunAsync(CliOptions.Parse(["--fix-sysctl"]), output, TextWriter.Null);

        Assert.Equal(0, code);
        Assert.Equal(1, rootActions.Calls);
        Assert.Contains("src_valid_mark=1", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_sysctl_reports_an_unavailable_helper()
    {
        var (runner, _, _, _) = CreateRunner(withConnection: false, rootAvailable: false);
        using var output = new StringWriter();

        var code = await runner.RunAsync(CliOptions.Parse(["--fix-sysctl"]), output, TextWriter.Null);

        Assert.Equal(1, code);
        Assert.Contains("not installed", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_command_is_a_typed_usage_failure()
    {
        var (runner, _, _, _) = CreateRunner(withConnection: false);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var code = await runner.RunAsync(CliOptions.Parse(["--dns-mode", "nonsense"]), output, error);

        Assert.Equal(2, code);
        Assert.NotEqual(string.Empty, error.ToString());
    }

    [Fact]
    public async Task A_read_only_cli_refuses_the_privileged_action()
    {
        var (runner, _, _, _) = CreateRunner(withConnection: false, readOnly: true);
        using var output = new StringWriter();

        var code = await runner.RunAsync(new CliOptions(CliCommand.FixSysctl), output, TextWriter.Null);

        Assert.Equal(1, code);
        Assert.Contains("read-only", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expected_cli_failure_is_logged_with_its_code()
    {
        var logger = new FakeLogger();
        var store = new FakeConfigStore
        {
            ListError = new CoreError("config.list", "the profile list could not be read"),
        };
        var runtime = new FakeRuntimeInspector
        {
            NamesError = new CoreError("wg.list", "the WireGuard interfaces could not be read"),
        };
        var (runner, _, _, _) = CreateRunner(withConnection: false, store: store, runtime: runtime, logger: logger);
        using var output = new StringWriter();

        var code = await runner.RunAsync(new CliOptions(CliCommand.Status, Json: false), output, TextWriter.Null);

        Assert.Equal(1, code);
        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning && entry.Message.Contains("config.list", StringComparison.Ordinal));
        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("the profile list could not be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unexpected_cli_failure_is_logged_without_printing_the_raw_message()
    {
        var logger = new FakeLogger();
        var store = new FakeConfigStore { ThrowOnList = true };
        var (runner, _, _, _) = CreateRunner(withConnection: false, store: store, logger: logger);
        using var output = new StringWriter();

        var code = await runner.RunAsync(new CliOptions(CliCommand.Status, Json: false), output, TextWriter.Null);

        Assert.Equal(1, code);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.DoesNotContain("simulated profile listing failure", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expected_cli_failure_is_journaled_with_the_typed_operation()
    {
        var journal = new FakeOperationJournal();
        var store = new FakeConfigStore
        {
            ListError = new CoreError("config.list", "the profile list could not be read"),
        };
        var runtime = new FakeRuntimeInspector
        {
            NamesError = new CoreError("wg.list", "the WireGuard interfaces could not be read"),
        };
        var (runner, _, _, _) = CreateRunner(withConnection: false, store: store, runtime: runtime, journal: journal);
        using var output = new StringWriter();

        var code = await runner.RunAsync(new CliOptions(CliCommand.Status, Json: false), output, TextWriter.Null);

        Assert.Equal(1, code);
        Assert.Contains(
            journal.Entries,
            entry => entry.Operation == "cli.status" && entry.Message == "exit 1");
    }

    private static (CliRunner Runner, FakeRootActions RootActions, FakeNetworkManager NetworkManager, FakeStateStore State) CreateRunner(
        bool withConnection,
        bool rootAvailable = false,
        bool readOnly = false,
        FakeConfigStore? store = null,
        FakeRuntimeInspector? runtime = null,
        FakeLogger? logger = null,
        FakeOperationJournal? journal = null)
    {
        store ??= new FakeConfigStore();
        store.Files["wg0"] = AppTestData.SampleConfig;
        var state = new FakeStateStore();
        state.SeedCreated("wg0");
        var networkManager = new FakeNetworkManager();
        if (withConnection)
        {
            networkManager.Connections.Add(new NetworkManagerConnection("wg0", "wg0", IsActive: true, Permissions: ["user:alice"]));
        }

        var service = new TunnelService(
            store,
            runtime ?? new FakeRuntimeInspector(),
            TunnelScope.User,
            state,
            networkManager,
            "alice",
            importDirectory: Path.Combine(Path.GetTempPath(), "vpn-manager-cli-tests", Guid.NewGuid().ToString("N")));
        var rootActions = new FakeRootActions { Available = rootAvailable };
        return (new CliRunner(service, store.ConfigDirectory, rootActions, readOnly, logger, journal), rootActions, networkManager, state);
    }
}
