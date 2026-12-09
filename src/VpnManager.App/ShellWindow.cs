using Avalonia.Controls;
using Avalonia.Platform;
using Core.Diagnostics;
using Core.Mvp.Models;
using Core.Platform.Linux;
using Core.Mvp.Presentation;
using Core.Mvp.Services;
using Core.UI.Chrome;
using Core.UI.Dialogs;
using Core.UI.Hosting;
using Core.UI.Preferences;
using Avalonia.Threading;
using VpnManager.App.Views;
using VpnManager.Core.Presentation;

namespace VpnManager.App;

internal sealed class ShellWindow : IAsyncDisposable
{
    private static readonly TimeSpan TransferPollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StatePollInterval = TimeSpan.FromSeconds(3);

    private readonly CoreHost _host;
    private readonly CompositionRoot _root;
    private readonly TunnelListView _content;
    private readonly TunnelListPresenter _presenter;
    private readonly AppearanceService _appearance;
    private readonly SessionEndWatcher _sessionEnd;
    private readonly WindowPlacementService _placement;
    private readonly NmcliNetworkManagerMonitor _monitor = new();
    private readonly bool _readOnly;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _loopsStarted;
    private bool _disposed;

    internal ShellWindow(
        CoreHost host,
        CompositionRoot root,
        bool readOnly,
        SessionEndWatcher? sessionEnd = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(root);

        _host = host;
        _root = root;
        _readOnly = readOnly;
        _sessionEnd = sessionEnd ?? new SessionEndWatcher();

        var atomicFiles = new LinuxAtomicFileWriterFactory();
        var fileSystem = new LinuxFileSystemAdapter();
        _appearance = new AppearanceService(new JsonAppearanceStore(
            host.Paths.StateFile("preferences.json"),
            atomicFiles,
            fileSystem));

        Window = host.CreateWindow();
        Window.Notifications.Options = ProductNotificationOptions;
        Window.Title = TunnelListView.ProductTitle;
        Window.Icon = LoadIcon("avares://vpn-manager/Assets/app-icon.png");
        Window.Width = 1200;
        Window.Height = 800;
        Window.MinWidth = 720;
        Window.MinHeight = 520;
        Window.CloseBehavior = CloseBehavior.Quit;

        var placementPath = host.Paths.StateFile("window.json");
        _placement = new WindowPlacementService(Window, placementPath, atomicFiles, fileSystem);
        if (!File.Exists(placementPath))
        {
            Window.Opened += (_, _) =>
                Window.ApplyPlacement(new WindowPlacement(0, 0, 1200, 800, false));
        }

        _content = new TunnelListView();
        _content.AttachHost(Window);
        _content.SetReadOnly(readOnly);

        _presenter = new TunnelListPresenter(
            _content,
            root.Service,
            counterReader: root.CounterReader,
            routingPrerequisite: root.RoutingPrerequisite,
            notifier: root.Notifier,
            journal: root.Journal,
            connectivity: root.Connectivity,
            logger: _root.Logger,
            stateStore: root.StateStore);

        Window.ConfirmQuit = ConfirmCloseAsync;
        Window.ConfirmClose = ConfirmCloseAsync;

        Window.SetApplicationMenu(ApplicationMenu(readOnly));
        Window.SetAbout(BuildAbout());
        Window.SetAppearance(_appearance);
        Window.CommandInvoked += (_, id) => _content.HandleCommand(id);

        Window.Navigation.Push(TunnelListView.ProductTitle, string.Empty, _content);
        _content.Publish();

        _sessionEnd.Ending += () =>
        {
            _root.Logger.Log(LogLevel.Information, "the session is ending; closing the window.");
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    Window.Close();
                }
                catch (Exception)
                {
                }
            });
        };

        Window.Opened += OnOpened;
        _ = StartSessionWatcherAsync();
    }

    internal CoreWindow Window { get; }

    internal static NotificationOptions ProductNotificationOptions { get; } = new()
    {
        ToastDuration = TimeSpan.FromSeconds(10),
        ToastPlacement = NotificationPlacement.TopCenter,
        IsToastStretched = true,
        IsBannerDismissible = true,
    };

    internal Func<TimeSpan, CancellationToken, Task> DelayAsync { get; set; } =
        static (delay, token) => Task.Delay(delay, token);

    internal void ApplyAppearance()
    {
        try
        {
            _appearance.Apply();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _root.Logger.Log(LogLevel.Warning, "The appearance preference could not be applied.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();
        _sessionEnd.Dispose();
        _monitor.Dispose();
        await _presenter.DeactivateAsync().ConfigureAwait(true);
        await _presenter.DisposeAsync().ConfigureAwait(true);
        _lifetime.Dispose();
    }

    private async Task StartSessionWatcherAsync()
    {
        try
        {
            await _sessionEnd.StartAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
        }
    }

    private async ValueTask<bool> ConfirmCloseAsync() =>
        _sessionEnd.IsEnding || await _presenter.ConfirmCloseAsync().ConfigureAwait(true);

    private void OnOpened(object? sender, EventArgs e)
    {
        if (Environment.GetEnvironmentVariable("VPN_MANAGER_FRAME_TRACE") == "1")
        {
            Window.RequestAnimationFrame(_ => Console.Out.WriteLine(
                $"first-frame {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"));
        }

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            await _presenter.InitializeAsync().ConfigureAwait(true);
            await _presenter.ActivateAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _content.SetError(exception.Message);
        }

        if (_loopsStarted || _disposed)
        {
            return;
        }

        _loopsStarted = true;
        _monitor.Changed += OnNetworkManagerChanged;
        _monitor.Start();
        _ = PollTransferLoopAsync();
        _ = PollStateLoopAsync();
    }

    private async Task PollTransferLoopAsync()
    {
        while (!_lifetime.IsCancellationRequested)
        {
            try
            {
                await DelayAsync(TransferPollInterval, _lifetime.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (Window.IsVisible)
            {
                try
                {
                    _presenter.PollTransfer();
                }
                catch (Exception)
                {
                }
            }
        }
    }

    private void OnNetworkManagerChanged() =>
        Dispatcher.UIThread.Post(() => _ = PollStateFromEventAsync());

    private async Task PollStateFromEventAsync()
    {
        try
        {
            await _presenter.PollStateAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
        }
    }

    private async Task PollStateLoopAsync()
    {
        while (!_lifetime.IsCancellationRequested)
        {
            try
            {
                await DelayAsync(StatePollInterval, _lifetime.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await _presenter.PollStateAsync().ConfigureAwait(true);
            }
            catch (Exception)
            {
            }
        }
    }

    internal static CommandSet ApplicationMenu(bool readOnly) => new(
    [
        new AppCommand("paste", "Paste profile\u2026", IsEnabled: !readOnly, Group: "import"),
        new AppCommand("import", "Import\u2026", IsEnabled: !readOnly, Group: "import"),
        new AppCommand("export", "Export\u2026", Group: "import"),
        new AppCommand("backup", "Back up state\u2026", Group: "state"),
        new AppCommand("restore", "Restore state\u2026", IsEnabled: !readOnly, Group: "state"),
    ]);

    private static AboutInfo BuildAbout() => new(
        TunnelListView.ProductTitle,
        Program.Version,
        string.Concat(
            "Copyright (C) 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>\n\n",
            "This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version.\n\n",
            "This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE."),
        new Uri("https://github.com/benmoussa-younes/vpn-manager"),
        "GNU GPL v3.0 or later",
        new Uri("https://www.gnu.org/licenses/gpl-3.0.html"));

    private static WindowIcon? LoadIcon(string uri)
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri(uri));
            return new WindowIcon(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
