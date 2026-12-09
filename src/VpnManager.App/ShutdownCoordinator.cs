using Core.Diagnostics;

namespace VpnManager.App;

internal sealed class ShutdownCoordinator
{
    private readonly Func<ValueTask> _disposeShell;
    private readonly Func<ValueTask> _shutdownHost;
    private readonly Action _shutdownDesktop;
    private readonly IApplicationLogger? _logger;
    private int _started;

    internal ShutdownCoordinator(
        Func<ValueTask> disposeShell,
        Func<ValueTask> shutdownHost,
        Action shutdownDesktop,
        IApplicationLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(disposeShell);
        ArgumentNullException.ThrowIfNull(shutdownHost);
        ArgumentNullException.ThrowIfNull(shutdownDesktop);

        _disposeShell = disposeShell;
        _shutdownHost = shutdownHost;
        _shutdownDesktop = shutdownDesktop;
        _logger = logger;
    }

    internal bool IsStarted => Volatile.Read(ref _started) != 0;

    internal async ValueTask RunAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return;
        }

        try
        {
            await _disposeShell().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Error, $"shell disposal failed: {exception.GetType().Name}");
        }

        try
        {
            await _shutdownHost().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Error, $"host shutdown failed: {exception.GetType().Name}");
        }
        finally
        {
            _shutdownDesktop();
        }
    }
}
