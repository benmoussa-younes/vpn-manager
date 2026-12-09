using System.Net.Sockets;

namespace VpnManager.Core.Services;

public sealed class SingleInstanceGuard : IDisposable
{
    private const byte ActivationByte = 1;

    private readonly string _socketPath;
    private Socket? _listener;
    private CancellationTokenSource? _lifetime;
    private bool _disposed;

    public SingleInstanceGuard(string socketPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(socketPath);
        _socketPath = socketPath;
    }

    public event Action? ActivationRequested;

    public static string DefaultSocketPath()
    {
        var runtimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var directory = string.IsNullOrEmpty(runtimeDirectory) ? Path.GetTempPath() : runtimeDirectory;
        return Path.Combine(directory, $"vpn-manager-{Environment.UserName}.sock");
    }

    public bool TryAcquire()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (TryActivateRunningInstance())
        {
            return false;
        }

        DeleteSocketFile();

        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            listener.Bind(new UnixDomainSocketEndPoint(_socketPath));
        }
        catch (SocketException)
        {
            listener.Dispose();
            return false;
        }

        SetOwnerOnly(_socketPath);
        listener.Listen(1);
        _listener = listener;

        _lifetime = new CancellationTokenSource();
        _ = AcceptLoopAsync(listener, _lifetime.Token);
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _lifetime?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _lifetime?.Dispose();
        _listener?.Dispose();
        DeleteSocketFile();
    }

    private bool TryActivateRunningInstance()
    {
        if (!File.Exists(_socketPath))
        {
            return false;
        }

        try
        {
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            client.Connect(new UnixDomainSocketEndPoint(_socketPath));
            client.Send([ActivationByte]);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private async Task AcceptLoopAsync(Socket listener, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Socket connection;
            try
            {
                connection = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            try
            {
                using (connection)
                {
                    var buffer = new byte[1];
                    await connection.ReceiveAsync(buffer, SocketFlags.None, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }

            ActivationRequested?.Invoke();
        }
    }

    private void DeleteSocketFile()
    {
        try
        {
            if (File.Exists(_socketPath))
            {
                File.Delete(_socketPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void SetOwnerOnly(string path)
    {
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
