using System.Net.Sockets;
using Tmds.DBus.Protocol;

namespace VpnManager.App;

internal sealed class SessionEndWatcher : IDisposable
{
    private const string Service = "org.gnome.SessionManager";
    private const string ManagerPath = "/org/gnome/SessionManager";
    private const string ManagerInterface = "org.gnome.SessionManager";
    private const string ClientInterface = "org.gnome.SessionManager.ClientPrivate";

    private readonly string _service;
    private DBusConnection? _connection;
    private string? _clientPath;
    private IDisposable? _stop;
    private IDisposable? _query;
    private IDisposable? _end;
    private IDisposable? _cancel;
    private int _ending;
    private int _closing;

    internal SessionEndWatcher(string service = Service)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        _service = service;
    }

    internal bool IsEnding => Volatile.Read(ref _ending) != 0;

    internal async Task StartAsync()
    {
        if (_connection is not null || DBusAddress.Session is not { Length: > 0 } address)
        {
            return;
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            var clientPath = await RegisterAsync(connection).ConfigureAwait(false);
            if (clientPath is null)
            {
                connection.Dispose();
                return;
            }

            _connection = connection;
            _clientPath = clientPath;

            _stop = await connection
                .AddMatchAsync(Rule(clientPath, "Stop"), _ => OnEndSession(), emitOnCapturedContext: false, ObserverFlags.None, state: null)
                .ConfigureAwait(false);
            _query = await connection
                .AddMatchAsync(Rule(clientPath, "QueryEndSession"), _ => OnQueryEndSession(), emitOnCapturedContext: false, ObserverFlags.None, state: null)
                .ConfigureAwait(false);
            _end = await connection
                .AddMatchAsync(Rule(clientPath, "EndSession"), _ => OnEndSession(), emitOnCapturedContext: false, ObserverFlags.None, state: null)
                .ConfigureAwait(false);
            _cancel = await connection
                .AddMatchAsync(Rule(clientPath, "CancelEndSession"), _ => OnCancelEndSession(), emitOnCapturedContext: false, ObserverFlags.None, state: null)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or IOException or SocketException or InvalidOperationException)
        {
            _query?.Dispose();
            _end?.Dispose();
            _stop?.Dispose();
            _cancel?.Dispose();
            _query = null;
            _end = null;
            _stop = null;
            _cancel = null;
            _connection = null;
            _clientPath = null;
            connection.Dispose();
        }
    }

    internal event Action? Ending;

    internal void MarkEnding() => Interlocked.Exchange(ref _ending, 1);

    public void Dispose()
    {
        _query?.Dispose();
        _end?.Dispose();
        _stop?.Dispose();
        _cancel?.Dispose();
        _connection?.Dispose();
        _query = null;
        _end = null;
        _stop = null;
        _cancel = null;
        _connection = null;
        _clientPath = null;
    }

    private async Task<string?> RegisterAsync(DBusConnection connection)
    {
        try
        {
            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(
                _service,
                ManagerPath,
                ManagerInterface,
                "RegisterClient",
                "ss",
                MessageFlags.None);
            writer.WriteString("VPN Manager");
            writer.WriteString(string.Empty);
            return await connection
                .CallMethodAsync(
                    writer.CreateMessage(),
                    static (message, _) => message.GetBodyReader().ReadObjectPathAsString(),
                    null)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or IOException or SocketException or InvalidOperationException)
        {
            return null;
        }
    }

    private void OnQueryEndSession()
    {
        MarkEnding();
        _ = RespondAsync();
    }

    private void OnEndSession()
    {
        Interlocked.Exchange(ref _ending, 1);
        if (Interlocked.Exchange(ref _closing, 1) != 0)
        {
            return;
        }

        Ending?.Invoke();
    }

    private void OnCancelEndSession() => Interlocked.Exchange(ref _ending, 0);

    private async Task RespondAsync()
    {
        var connection = _connection;
        var clientPath = _clientPath;
        if (connection is null || clientPath is null)
        {
            return;
        }

        try
        {
            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(
                _service,
                clientPath,
                ClientInterface,
                "EndSessionResponse",
                "bs",
                MessageFlags.None);
            writer.WriteBool(true);
            writer.WriteString(string.Empty);
            await connection.CallMethodAsync(writer.CreateMessage()).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or IOException or SocketException or InvalidOperationException)
        {
        }
    }

    private static MatchRule Rule(string path, string member) => new()
    {
        Type = MessageType.Signal,
        Interface = ClientInterface,
        Path = path,
        Member = member,
    };
}
