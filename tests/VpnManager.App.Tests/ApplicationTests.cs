using Core.Diagnostics;
using Core.Platform.Linux;
using Core.UI.Hosting;
using VpnManager.App.Cli;
using VpnManager.App.Privileges;
using VpnManager.App.State;
using VpnManager.App.Tests.Fakes;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.State;

namespace VpnManager.App.Tests;

public sealed class ApplicationTests
{
    [Fact]
    public void Self_test_passes_on_the_product_contracts()
    {
        using var output = new StringWriter();

        var code = SelfTest.Run(output);

        Assert.Equal(0, code);
        Assert.Contains("SELF-TEST PASS", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Cli_parses_status_json_and_connect()
    {
        var status = CliOptions.Parse(["--status", "--json"]);
        Assert.Equal(CliCommand.Status, status.Command);
        Assert.True(status.Json);

        var connect = CliOptions.Parse(["--connect", "wg0"]);
        Assert.Equal(CliCommand.Connect, connect.Command);
        Assert.Equal("wg0", connect.Name);
    }

    [Fact]
    public void Cli_parses_the_policy_and_rejects_an_unknown_mode()
    {
        var policy = CliOptions.Parse(
        [
            "--policy", "wg0",
            "--auto-reconnect", "off",
            "--dns-mode", "split",
            "--dns-search", "corp.example,lab.example",
        ]);

        Assert.Equal(CliCommand.Policy, policy.Command);
        Assert.False(policy.AutoReconnect);
        Assert.Equal(NetworkManagerDnsMode.Split, policy.DnsMode);
        Assert.Equal(["corp.example", "lab.example"], policy.DnsSearchDomains);

        var bad = CliOptions.Parse(["--policy", "wg0", "--dns-mode", "nonsense"]);
        Assert.NotNull(bad.Error);
    }

    [Fact]
    public void The_retired_dns_mode_is_refused_by_the_cli()
    {
        var options = CliOptions.Parse(["--policy", "wg0", "--dns-mode", "full"]);

        Assert.NotNull(options.Error);
        Assert.Contains("profile, system or split", options.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_dns_search_value_means_clear_the_stored_list()
    {
        var options = CliOptions.Parse(["--policy", "wg0", "--dns-search", string.Empty]);

        Assert.Null(options.Error);
        Assert.NotNull(options.DnsSearchDomains);
        Assert.Empty(options.DnsSearchDomains);
    }

    [Fact]
    public void A_dns_search_without_a_value_is_an_error()
    {
        var options = CliOptions.Parse(["--policy", "wg0", "--dns-search"]);

        Assert.NotNull(options.Error);
    }

    [Fact]
    public void A_missing_runtime_directory_is_created_owner_only_under_the_state_home()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpn-runtime-" + Guid.NewGuid().ToString("N"));
        var savedRuntime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var savedState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        try
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", null);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", root);

            var directory = Program.EnsureRuntimeDirectory();

            Assert.NotNull(directory);
            Assert.StartsWith(root, directory, StringComparison.Ordinal);
            Assert.EndsWith(
                Path.Combine("benmoussa", "vpn-manager", "run"),
                directory,
                StringComparison.Ordinal);
            Assert.Equal(directory, Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"));
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(directory));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", savedRuntime);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", savedState);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void A_legacy_fallback_runtime_directory_with_only_stale_socket_files_is_removed()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpn-runtime-" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "vpn-manager", "run");
        var savedRuntime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var savedState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        try
        {
            Directory.CreateDirectory(legacy);
            File.SetUnixFileMode(
                legacy,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllText(Path.Combine(legacy, "benmoussa-vpn-manager.socket"), string.Empty);
            File.WriteAllText(Path.Combine(legacy, "benmoussa-vpn-manager.socket.lock"), string.Empty);
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", null);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", root);

            var directory = Program.EnsureRuntimeDirectory();

            Assert.NotNull(directory);
            Assert.True(Directory.Exists(directory));
            Assert.False(Directory.Exists(legacy));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", savedRuntime);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", savedState);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void A_legacy_fallback_runtime_directory_with_other_files_is_left_untouched()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpn-runtime-" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "vpn-manager", "run");
        var savedRuntime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var savedState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        try
        {
            Directory.CreateDirectory(legacy);
            File.SetUnixFileMode(
                legacy,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var note = Path.Combine(legacy, "keep.txt");
            File.WriteAllText(note, "keep");
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", null);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", root);

            var directory = Program.EnsureRuntimeDirectory();

            Assert.NotNull(directory);
            Assert.True(Directory.Exists(legacy));
            Assert.True(File.Exists(note));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", savedRuntime);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", savedState);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void A_live_legacy_runtime_socket_is_left_untouched()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpn-runtime-" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "vpn-manager", "run");
        var savedRuntime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var savedState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        try
        {
            Directory.CreateDirectory(legacy);
            File.SetUnixFileMode(
                legacy,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            using var listener = new System.Net.Sockets.Socket(
                System.Net.Sockets.AddressFamily.Unix,
                System.Net.Sockets.SocketType.Stream,
                System.Net.Sockets.ProtocolType.Unspecified);
            listener.Bind(new System.Net.Sockets.UnixDomainSocketEndPoint(
                Path.Combine(legacy, "benmoussa-vpn-manager.socket")));
            listener.Listen(1);
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", null);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", root);

            var directory = Program.EnsureRuntimeDirectory();

            Assert.NotNull(directory);
            Assert.True(Directory.Exists(legacy));
            Assert.NotEmpty(Directory.EnumerateFileSystemEntries(legacy));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", savedRuntime);
            Environment.SetEnvironmentVariable("XDG_STATE_HOME", savedState);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void An_existing_runtime_directory_is_kept()
    {
        var saved = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        try
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", "/run/user/4242");

            Assert.Equal("/run/user/4242", Program.EnsureRuntimeDirectory());
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", saved);
        }
    }

    [Fact]
    public async Task Shutdown_runs_once_whichever_path_asks_first()
    {
        var disposed = 0;
        var hostShutdown = 0;
        var desktop = 0;
        var coordinator = new ShutdownCoordinator(
            () =>
            {
                disposed++;
                return ValueTask.CompletedTask;
            },
            () =>
            {
                hostShutdown++;
                return ValueTask.CompletedTask;
            },
            () => desktop++);

        await Task.WhenAll(coordinator.RunAsync().AsTask(), coordinator.RunAsync().AsTask());
        await coordinator.RunAsync();

        Assert.True(coordinator.IsStarted);
        Assert.Equal(1, disposed);
        Assert.Equal(1, hostShutdown);
        Assert.Equal(1, desktop);
    }

    [Fact]
    public async Task A_failing_shell_disposal_still_shuts_down_the_host_and_desktop()
    {
        var logger = new FakeLogger();
        var hostShutdown = 0;
        var desktop = 0;
        var coordinator = new ShutdownCoordinator(
            () => ValueTask.FromException(new InvalidOperationException("shell disposal failed")),
            () =>
            {
                hostShutdown++;
                return ValueTask.CompletedTask;
            },
            () => desktop++,
            logger);

        await coordinator.RunAsync();

        Assert.Equal(1, hostShutdown);
        Assert.Equal(1, desktop);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public void Cli_parses_the_fixed_privileged_action()
    {
        var options = CliOptions.Parse(["--fix-sysctl"]);

        Assert.Equal(CliCommand.FixSysctl, options.Command);
        Assert.Null(options.Error);
    }

    [Fact]
    public void The_wayland_window_identity_matches_the_desktop_entry()
    {
        Assert.Equal("vpn-manager", Program.WaylandOptions().AppId);
    }

    [Fact]
    public void The_privileged_request_carries_only_the_fixed_helper_and_verb()
    {
        var request = PkexecRootActionService.BuildRequest();

        Assert.Equal(PkexecRootActionService.PkexecPath, request.FileName);
        Assert.Equal([PkexecRootActionService.HelperPath, PkexecRootActionService.Verb], request.Arguments);
    }

    [Theory]
    [InlineData("--policy", "wg0")]
    [InlineData("--policy", "wg0", "--auto-reconnect", "maybe")]
    [InlineData("--policy", "wg0", "--dns-mode", "nonsense")]
    [InlineData("--connect", "--json")]
    public void Cli_rejects_an_incomplete_or_invalid_policy(string first, params string[] rest)
    {
        var options = CliOptions.Parse([first, .. rest]);

        Assert.NotNull(options.Error);
    }

    [Fact]
    public void Cli_rejects_a_command_without_a_profile_name()
    {
        var options = CliOptions.Parse(["--connect"]);

        Assert.Equal(CliCommand.Connect, options.Command);
        Assert.NotNull(options.Error);
    }

    [Fact]
    public void Launch_options_read_the_config_directory_and_the_read_only_flag()
    {
        string[] arguments = ["--config-dir", "/tmp/tunnels", "--read-only"];

        Assert.Equal("/tmp/tunnels", LaunchOptions.ReadValue(arguments, LaunchOptions.ConfigDirectoryFlag));
        Assert.True(LaunchOptions.IsReadOnly(arguments));
        Assert.False(LaunchOptions.IsReadOnly([]));
    }

    [Fact]
    public void State_store_round_trips_through_save_and_load()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vpn-manager-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            var atomicFiles = new LinuxAtomicFileWriterFactory();
            var fileSystem = new LinuxFileSystemAdapter();
            var path = Path.Combine(directory, "state.json");
            var store = new JsonApplicationStateStore(path, atomicFiles, fileSystem);

            var saved = store.Save(new ApplicationState());
            Assert.True(saved.IsSuccess, saved.TryGetError(out var saveError) ? saveError.Message : string.Empty);

            var loaded = store.Load();
            Assert.True(loaded.IsSuccess);

        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void A_state_file_with_the_retired_dns_mode_still_loads()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vpn-manager-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            var path = Path.Combine(directory, "state.json");
            File.WriteAllText(path, """
                {
                  "version": 2,
                  "lastScope": null,
                  "tunnels": [
                    {
                      "name": "wg0",
                      "scope": "User",
                      "source": "imported",
                      "peerCount": 1,
                      "listenPort": null,
                      "updatedAt": "2026-11-22T14:22:31.9617714+00:00",
                      "verified": false,
                      "autoReconnect": true,
                      "dnsMode": "FullTunnel",
                      "dnsSearchDomains": []
                    }
                  ],
                  "displayNames": { "wg0": "Proton" }
                }
                """);
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            var store = new JsonApplicationStateStore(path, new LinuxAtomicFileWriterFactory(), new LinuxFileSystemAdapter());
            var loaded = store.Load();

            Assert.True(loaded.IsSuccess, loaded.TryGetError(out var error) ? error.Message : string.Empty);
            Assert.Equal(NetworkManagerDnsMode.Profile, loaded.Value.Tunnels[0].DnsMode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Composition_root_uses_the_host_paths_and_the_operator_config_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpn-manager-tests", Guid.NewGuid().ToString("N"));
        var home = Path.Combine(root, "home");
        var configHome = Path.Combine(root, "config");
        var stateHome = Path.Combine(root, "state");
        var runtime = Path.Combine(root, "run");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(configHome);
        Directory.CreateDirectory(stateHome);
        Directory.CreateDirectory(runtime);

        var environment = new XdgEnvironment(home, configHome, stateHome, null, null, runtime, null, null);
        var platform = LinuxPlatform.Create(new XdgPathResolver(environment));
        var created = CoreHost.Create(new CoreHostOptions(
            "benmoussa",
            "vpn-manager",
            SingleInstance: false,
            Platform: platform));

        Assert.True(created.IsSuccess);
        var host = created.Value;

        try
        {
            var profiles = Path.Combine(root, "profiles");
            Directory.CreateDirectory(profiles);

            var composition = new CompositionRoot(host, profiles);
            Assert.Equal(profiles, composition.Store.ConfigDirectory);
            var stateFile = host.Paths.StateFile("state.json");
            Assert.Equal("state.json", Path.GetFileName(stateFile));
            Assert.Equal(
                Path.TrimEndingDirectorySeparator(host.Paths.StateDirectory),
                Path.GetDirectoryName(stateFile));
        }
        finally
        {
            await host.ShutdownAsync();
            Directory.Delete(root, recursive: true);
        }
    }
}
