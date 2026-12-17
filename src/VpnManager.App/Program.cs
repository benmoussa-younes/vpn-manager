using System.Net.Sockets;
using System.Runtime.InteropServices;
using Avalonia;
using Core.Diagnostics;
using Core.Platform.Linux;
using Core.Security;
using Core.UI.Hosting;
using VpnManager.App.Cli;
using VpnManager.App.Diagnostics;
using VpnManager.App.DBus;
using VpnManager.App.Privileges;

namespace VpnManager.App;

internal static class Program
{
    internal const string ApplicationId = "vpn-manager";

    internal const string Vendor = "benmoussa";

    internal const string Application = "vpn-manager";

    public static string Version { get; } = ReadVersion();

    internal static CoreHost? Host { get; private set; }

    private static string ReadVersion()
    {
        var version = typeof(Program).Assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    [STAThread]
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Contains("--self-test", StringComparer.Ordinal))
        {
            return SelfTest.Run(Console.Out);
        }

        if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
        {
            PrintUsage();
            return 0;
        }

        if (args.Contains("--version", StringComparer.Ordinal))
        {
            Console.WriteLine($"VPN Manager {Version}");
            Console.WriteLine("Copyright (C) 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>");
            Console.WriteLine("License GPL-3.0-or-later: GNU GPL v3 or later <https://www.gnu.org/licenses/gpl-3.0.html>.");
            Console.WriteLine("This is free software: you may change and redistribute it. There is NO WARRANTY.");
            return 0;
        }

        EnsureRuntimeDirectory();

        if (DiagnosticsCommand.IsRequested(args))
        {
            return RunDiagnostics(args);
        }

        if (args.Contains("--dbus", StringComparer.Ordinal))
        {
            return RunDbusAsync(args).GetAwaiter().GetResult();
        }

        if (CliOptions.IsRequested(args))
        {
            return RunCli(args);
        }

        var created = CoreHost.Create(HostOptions(singleInstance: true));
        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"vpn-manager: {hostError.Message}");
            return 1;
        }

        var host = created.Value;
        Host = host;

        try
        {
            if (!host.TryStart())
            {
                return 0;
            }

            StartDesktopLifetime(BuildAvaloniaApp(), args);
        }
        finally
        {
            Host = null;
            host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
        }

        return 0;
    }

    internal static string? EnsureRuntimeDirectory()
    {
        if (Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } existing)
        {
            return existing;
        }

        var stateHome = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        if (string.IsNullOrEmpty(stateHome))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(home))
            {
                return null;
            }

            stateHome = Path.Combine(home, ".local", "state");
        }

        var directory = Path.Combine(stateHome, "benmoussa", "vpn-manager", "run");
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(
            directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        RemoveLegacyRuntimeDirectory(stateHome, directory);
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", directory);
        return directory;
    }

    private static void RemoveLegacyRuntimeDirectory(string stateHome, string currentDirectory)
    {
        try
        {
            var legacy = Path.Combine(stateHome, "vpn-manager", "run");
            if (string.Equals(Path.GetFullPath(legacy), Path.GetFullPath(currentDirectory), StringComparison.Ordinal))
            {
                return;
            }

            if (!Directory.Exists(legacy))
            {
                return;
            }

            if ((File.GetAttributes(legacy) & FileAttributes.ReparsePoint) != 0)
            {
                return;
            }

            if (!LinuxFileSystem.TryStat(legacy, out var status)
                || status.Type != LinuxFileType.Directory
                || (status.Mode & 0x3F) != 0)
            {
                return;
            }

            string[] expected = ["benmoussa-vpn-manager.socket", "benmoussa-vpn-manager.socket.lock"];
            var entries = Directory.GetFileSystemEntries(legacy);
            foreach (var entry in entries)
            {
                var name = Path.GetFileName(entry);
                if (!expected.Contains(name, StringComparer.Ordinal))
                {
                    return;
                }
            }

            var socketPath = Path.Combine(legacy, "benmoussa-vpn-manager.socket");
            if (entries.Contains(socketPath, StringComparer.Ordinal) && IsSocketActive(socketPath))
            {
                return;
            }

            foreach (var entry in entries)
            {
                File.Delete(entry);
            }

            Directory.Delete(legacy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }

    private static bool IsSocketActive(string path)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        try
        {
            socket.ConnectAsync(new UnixDomainSocketEndPoint(path), timeout.Token).AsTask().GetAwaiter().GetResult();
            return true;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    internal static string ResolveConfigDirectory(CoreHost host, string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(arguments);

        var value = LaunchOptions.ReadValue(arguments, LaunchOptions.ConfigDirectoryFlag);
        return string.IsNullOrWhiteSpace(value) ? host.Paths.ConfigDirectory : Path.GetFullPath(value);
    }

    internal static Action<AppBuilder, string[]> StartDesktopLifetime { get; set; } =
        static (builder, arguments) => builder.StartWithClassicDesktopLifetime(arguments);

    internal static WaylandPlatformOptions WaylandOptions() => new() { AppId = ApplicationId };

    public static AppBuilder BuildAvaloniaApp() =>
        CoreAppBuilder.Configure<App>(ApplicationId)
            .With(WaylandOptions())
            .LogToTrace();

    internal static void PrintUsage()
    {
        Console.WriteLine("VPN Manager");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  vpn-manager                      start the GUI");
        Console.WriteLine("  vpn-manager --config-dir <path>  manage a specific directory");
        Console.WriteLine("  vpn-manager --read-only          browse and export, change nothing");
        Console.WriteLine("  vpn-manager --diagnostics        report what is readable without a display");
        Console.WriteLine("  vpn-manager --status [--json]    print the profiles and their policy");
        Console.WriteLine("  vpn-manager --connect <profile>  bring a profile up through NetworkManager");
        Console.WriteLine("  vpn-manager --disconnect <profile>  take a profile down");
        Console.WriteLine("  vpn-manager --policy <profile> [--auto-reconnect on|off] [--dns-mode profile|system|split] [--dns-search a,b|'']");
        Console.WriteLine("  vpn-manager --fix-sysctl       set the full-tunnel sysctl through polkit");
        Console.WriteLine("  vpn-manager --dbus             run the session D-Bus service");
        Console.WriteLine("  vpn-manager --self-test          run the display-free self-test");
        Console.WriteLine("  vpn-manager --version            print the version");
        Console.WriteLine("  vpn-manager --help               print this text");
    }

    private static async Task<int> RunDbusAsync(string[] arguments)
    {
        var created = CoreHost.Create(HostOptions(singleInstance: false));
        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"vpn-manager: {hostError.Message}");
            return 1;
        }

        var host = created.Value;
        using var stopping = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            stopping.Cancel();
        };
        Console.CancelKeyPress += cancel;
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
        {
            context.Cancel = true;
            stopping.Cancel();
        });

        VpnManagerDbusService? service = null;
        try
        {
            var root = new CompositionRoot(
                host,
                ResolveConfigDirectory(host, arguments),
                LaunchOptions.IsReadOnly(arguments));
            service = new VpnManagerDbusService(
                root.Service,
                root.Store.ConfigDirectory,
                root.Logger,
                root.Journal);
            if (!await service.TryStartAsync(stopping.Token).ConfigureAwait(false))
            {
                Console.Error.WriteLine($"vpn-manager: {VpnManagerDbusService.ServiceName} is already owned by another process.");
                return 1;
            }

            Console.WriteLine($"{VpnManagerDbusService.ServiceName} on {VpnManagerDbusService.ObjectPath}");
            var idle = VpnManagerDbusService.RunAsync(stopping.Token);
            if (await Task.WhenAny(idle, service.Disconnected).ConfigureAwait(false) != idle)
            {
                Console.Error.WriteLine("vpn-manager: the session bus closed; stopping.");
                return 0;
            }

            await idle.ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
        catch (Exception exception)
        {
            host.Logger.Log(LogLevel.Error, SecretRedaction.Scrub($"dbus service: {exception.GetType().Name}: {exception.Message}"));
            host.CrashLog.Write(exception, "dbus");
            Console.Error.WriteLine("vpn-manager: the D-Bus service failed unexpectedly.");
            return 1;
        }
        finally
        {
            if (service is not null)
            {
                await service.DisposeAsync().ConfigureAwait(false);
            }

            Console.CancelKeyPress -= cancel;
            await host.ShutdownAsync().ConfigureAwait(false);
        }
    }

    private static int RunCli(string[] arguments)
    {
        var options = CliOptions.Parse(arguments);
        var created = CoreHost.Create(HostOptions(singleInstance: false));
        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"vpn-manager: {hostError.Message}");
            return 1;
        }

        var host = created.Value;
        try
        {
            var root = new CompositionRoot(
                host,
                ResolveConfigDirectory(host, arguments),
                LaunchOptions.IsReadOnly(arguments));
            var runner = new CliRunner(
                root.Service,
                root.Store.ConfigDirectory,
                new PkexecRootActionService(root.ProcessRunner),
                readOnly: LaunchOptions.IsReadOnly(arguments),
                logger: root.Logger,
                journal: root.Journal);
            return runner.RunAsync(options, Console.Out, Console.Error).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            host.Logger.Log(LogLevel.Error, SecretRedaction.Scrub($"cli: {exception.GetType().Name}: {exception.Message}"));
            host.CrashLog.Write(exception, "cli");
            Console.Error.WriteLine("vpn-manager: the command failed unexpectedly.");
            return 1;
        }
        finally
        {
            host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static int RunDiagnostics(string[] arguments)
    {
        var created = CoreHost.Create(HostOptions(singleInstance: false));
        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"vpn-manager: {hostError.Message}");
            return 1;
        }

        var host = created.Value;
        try
        {
            var root = new CompositionRoot(
                host,
                ResolveConfigDirectory(host, arguments),
                readOnly: true);
            return DiagnosticsCommand.RunAsync(Console.Out, root).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            host.Logger.Log(LogLevel.Error, SecretRedaction.Scrub($"diagnostics: {exception.GetType().Name}: {exception.Message}"));
            host.CrashLog.Write(exception, "diagnostics");
            Console.Error.WriteLine("vpn-manager: diagnostics failed unexpectedly.");
            return 1;
        }
        finally
        {
            host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static CoreHostOptions HostOptions(bool singleInstance) => new(
        Vendor,
        Application,
        SingleInstance: singleInstance,
        Platform: LinuxPlatform.Create(new XdgPathResolver()),
        IncludeUserInSingleInstanceName: false);
}
