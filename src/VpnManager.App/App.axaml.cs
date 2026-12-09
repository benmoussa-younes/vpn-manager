using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Core.UI.Hosting;

namespace VpnManager.App;

public partial class App : CoreApplication
{
    private ShutdownCoordinator? _shutdown;
    private PosixSignalRegistration? _sigterm;
    private PosixSignalRegistration? _sigint;

    protected override string ApplicationId => Program.ApplicationId;

    public override void Initialize()
    {
        base.Initialize();
        AvaloniaXamlLoader.Load(this);
    }

    private void OnSessionSignal(PosixSignalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var shutdown = _shutdown;
        if (shutdown is null || shutdown.IsStarted)
        {
            return;
        }

        context.Cancel = true;
        Dispatcher.UIThread.Post(() => _ = ExitWithinDeadlineAsync(shutdown));
    }

    private static async Task ExitWithinDeadlineAsync(ShutdownCoordinator shutdown)
    {
        var run = shutdown.RunAsync().AsTask();
        if (await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(4))).ConfigureAwait(true) == run)
        {
            try
            {
                await run.ConfigureAwait(true);
            }
            catch (Exception)
            {
            }

            return;
        }

        Environment.Exit(0);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        ShellWindow? shell = null;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (Program.Host is not { } host)
            {
                base.OnFrameworkInitializationCompleted();
                return;
            }

            host.Attach(this);

            var arguments = Environment.GetCommandLineArgs();
            var configDirectory = Program.ResolveConfigDirectory(host, arguments);
            var readOnly = LaunchOptions.IsReadOnly(arguments);
            var root = new CompositionRoot(host, configDirectory, readOnly);

            shell = new ShellWindow(host, root, readOnly);

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = shell.Window;

            var window = shell.Window;
            var ownedShell = shell;
            var shutdown = new ShutdownCoordinator(
                ownedShell.DisposeAsync,
                () => host.ShutdownAsync(),
                () => desktop.Shutdown(),
                root.Logger);
            _shutdown = shutdown;

            _sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSessionSignal);
            _sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSessionSignal);
            desktop.Exit += (_, _) =>
            {
                _sigterm?.Dispose();
                _sigint?.Dispose();
            };

            window.QuitRequested += () => shutdown.RunAsync();

            var windowClosed = false;
            window.Closed += (_, _) =>
            {
                windowClosed = true;
                _ = shutdown.RunAsync().AsTask();
            };

            void ShowIfOpen()
            {
                if (!windowClosed && !shutdown.IsStarted)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!windowClosed)
                        {
                            window.ShowWindow();
                        }
                    });
                }
            }

            host.ActivationRequested += ShowIfOpen;
            host.Activated += _ => ShowIfOpen();
        }

        base.OnFrameworkInitializationCompleted();

        shell?.ApplyAppearance();
    }
}
