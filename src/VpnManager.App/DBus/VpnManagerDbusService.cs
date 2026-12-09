using System.Text;
using Core.Diagnostics;
using Core.Results;
using Tmds.DBus.Protocol;
using VpnManager.App.Cli;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Services;
using VpnManager.Core.State;
using ProductOperationJournal = VpnManager.Core.State.IOperationJournal;

namespace VpnManager.App.DBus;

/// <summary>
/// The user-session D-Bus surface for enterprise orchestration. It exposes the
/// same headless operations as the CLI; it never runs on the system bus and never
/// requests privilege.
/// </summary>
internal sealed class VpnManagerDbusService : IPathMethodHandler, IAsyncDisposable
{
    internal const string ServiceName = "com.bit-crafts.VpnManager";
    internal const string ObjectPath = "/com/bit_crafts/VpnManager";
    internal const string InterfaceName = "com.bit_crafts.VpnManager1";

    internal const string ErrorName = "com.bit_crafts.VpnManager1.Failed";
    private const string IntrospectionXml = """
        <interface name="com.bit_crafts.VpnManager1">
          <method name="GetStatus"><arg type="s" direction="out"/></method>
          <method name="Version"><arg type="s" direction="out"/></method>
          <method name="Connect"><arg type="s" direction="in"/><arg type="s" direction="out"/></method>
          <method name="Disconnect"><arg type="s" direction="in"/><arg type="s" direction="out"/></method>
          <method name="SetPolicy">
            <arg type="s" direction="in"/><arg type="b" direction="in"/>
            <arg type="s" direction="in"/><arg type="s" direction="in"/>
            <arg type="s" direction="out"/>
          </method>
        </interface>
        """;

    private readonly TunnelService _service;
    private readonly CliRunner _cli;
    private readonly IApplicationLogger? _logger;
    private readonly ProductOperationJournal? _journal;
    private DBusConnection? _connection;
    private Task<Exception?>? _disconnected;

    internal VpnManagerDbusService(
        TunnelService service,
        string configDirectory,
        IApplicationLogger? logger = null,
        ProductOperationJournal? journal = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);

        _service = service;
        _logger = logger;
        _journal = journal;
        _cli = new CliRunner(service, configDirectory, logger: logger, journal: journal);
    }

    /// <inheritdoc />
    public string Path => ObjectPath;

    /// <inheritdoc />
    public bool HandlesChildPaths => false;

    /// <summary>
    /// Gets a task that completes when the session bus connection ends, so the
    /// process exits with the session instead of lingering without a bus.
    /// </summary>
    public Task<Exception?> Disconnected => _disconnected ?? Task.FromResult<Exception?>(null);

    /// <summary>Connects to the session bus and tries to own the well-known name.</summary>
    /// <param name="cancellationToken">Cancels the connection.</param>
    /// <returns><see langword="true"/> when this process owns the name; a second
    /// instance must exit instead of serving requests nobody will route to it.</returns>
    public async Task<bool> TryStartAsync(CancellationToken cancellationToken)
    {
        var address = DBusAddress.Session ?? throw new InvalidOperationException("No session D-Bus address is configured.");
        var connection = new DBusConnection(address);
        await connection.ConnectAsync().ConfigureAwait(false);
        if (!await connection.TryRequestNameAsync(ServiceName, RequestNameOptions.None).ConfigureAwait(false))
        {
            connection.Dispose();
            return false;
        }

        connection.AddMethodHandler(this);
        _connection = connection;
        _disconnected = connection.DisconnectedAsync();
        return true;
    }

    /// <summary>Waits until the cancellation token is cancelled.</summary>
    /// <param name="cancellationToken">The service lifetime.</param>
    public static Task RunAsync(CancellationToken cancellationToken) =>
        Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

    /// <inheritdoc />
    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        try
        {
            await DispatchAsync(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The caller cancelled or went away; there is nobody to answer.
        }
        catch (Exception exception)
        {
            // A body that does not match the signature, or any unexpected
            // failure, must answer with an error instead of tearing the session
            // service down: one bad call would otherwise stop every client.
            var member = context.Request.MemberAsString?.ToLowerInvariant() ?? "unknown";
            _logger?.Log(
                LogLevel.Error,
                $"dbus.{member}: {exception.GetType().Name}: {exception.Message}");
            _journal?.Record($"dbus.{member}", $"failed: {exception.GetType().Name}");
            TryReplyError(context);
        }
    }

    private async Task DispatchAsync(MethodContext context)
    {
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml(
                new ReadOnlyMemory<byte>[] { Encoding.UTF8.GetBytes(IntrospectionXml) },
                Array.Empty<string>());
            return;
        }

        var member = context.Request.MemberAsString;
        var reader = context.Request.GetBodyReader();

        switch (member)
        {
            case "GetStatus":
                ReplyResult(context, await StatusJsonAsync(context.RequestAborted).ConfigureAwait(false), "status");
                return;
            case "Version":
                Reply(context, Program.Version);
                return;
            case "Connect":
                ReplyResult(context, await _service.StartAsync(reader.ReadString(), context.RequestAborted).ConfigureAwait(false), "connect");
                return;
            case "Disconnect":
                ReplyResult(context, await _service.StopAsync(reader.ReadString(), context.RequestAborted).ConfigureAwait(false), "disconnect");
                return;
            case "SetPolicy":
                ReplyResult(context, await SetPolicyAsync(
                    reader.ReadString(),
                    reader.ReadBool(),
                    reader.ReadString(),
                    reader.ReadString(),
                    context.RequestAborted).ConfigureAwait(false), "policy");
                return;
            default:
                context.ReplyUnknownMethodError();
                return;
        }
    }

    private async Task<Result<string>> StatusJsonAsync(CancellationToken cancellationToken)
    {
        using var output = new StringWriter();
        var code = await _cli
            .RunAsync(new CliOptions(CliCommand.Status, Json: true), output, TextWriter.Null, cancellationToken)
            .ConfigureAwait(false);
        return code == 0
            ? Result<string>.Success(output.ToString())
            : Result<string>.Failure(new CoreError("dbus.status", "The status could not be read."));
    }

    private async Task<Result<string>> SetPolicyAsync(
        string name,
        bool autoReconnect,
        string modeText,
        string searchText,
        CancellationToken cancellationToken)
    {
        var mode = modeText.ToLowerInvariant() switch
        {
            "profile" => NetworkManagerDnsMode.Profile,
            "system" => NetworkManagerDnsMode.System,
            "split" => NetworkManagerDnsMode.Split,
            _ => (NetworkManagerDnsMode?)null,
        };

        if (mode is null)
        {
            return Result<string>.Failure(new CoreError("dbus.dns_mode", $"Unknown DNS mode '{modeText}'."));
        }

        var search = searchText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var policy = new TunnelPolicy(autoReconnect, mode.Value, search);
        var result = await _service.SetPolicyAsync(name, policy, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess
            ? Result<string>.Success("ok")
            : Result<string>.Failure(result.Error);
    }

    private void ReplyResult(MethodContext context, Result<string> result, string operation)
    {
        if (result.TryGetValue(out var value))
        {
            _journal?.Record($"dbus.{operation}", "ok");
            Reply(context, value);
            return;
        }

        _logger?.Log(LogLevel.Warning, $"dbus.{operation} failed: {result.Error.Code}");
        _journal?.Record($"dbus.{operation}", $"failed: {result.Error.Code}");
        context.ReplyError(ErrorName, result.Error.Message);
    }

    private static void TryReplyError(MethodContext context)
    {
        try
        {
            context.ReplyError(ErrorName, "The operation failed.");
        }
        catch (Exception)
        {
            // The connection is already unusable; there is nothing left to answer.
        }
    }

    private static void Reply(MethodContext context, string value)
    {
        using var writer = context.CreateReplyWriter("s");
        writer.WriteString(value);
        context.Reply(writer.CreateMessage());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_connection is { } connection)
        {
            _connection = null;
            connection.Dispose();
        }
    }
}
