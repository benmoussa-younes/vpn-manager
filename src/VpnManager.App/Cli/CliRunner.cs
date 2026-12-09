using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Diagnostics;
using VpnManager.Core.Model;
using VpnManager.Core.Runtime;
using VpnManager.App.Privileges;
using VpnManager.Core.Services;
using VpnManager.Core.State;
using ProductOperationJournal = VpnManager.Core.State.IOperationJournal;

namespace VpnManager.App.Cli;

internal sealed record CliTunnel(
    string Name,
    string State,
    string Source,
    bool Configured,
    int Peers,
    bool AutoReconnect,
    string DnsMode,
    IReadOnlyList<string> DnsSearchDomains,
    string? DnsContainment,
    IReadOnlyList<string> DnsServers,
    IReadOnlyList<string> DnsDomains);

internal sealed record CliStatus(string Version, string ConfigDirectory, IReadOnlyList<CliTunnel> Tunnels);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(CliStatus))]
internal sealed partial class CliJsonContext : JsonSerializerContext
{
}

/// <summary>
/// The headless command implementation. It receives the domain service and writes
/// only text or source-generated JSON, so it is testable without a display.
/// </summary>
internal sealed class CliRunner
{
    private readonly TunnelService _service;
    private readonly string _configDirectory;
    private readonly IRootActionService? _rootActions;
    private readonly bool _readOnly;
    private readonly IApplicationLogger? _logger;
    private readonly ProductOperationJournal? _journal;

    internal CliRunner(
        TunnelService service,
        string configDirectory,
        IRootActionService? rootActions = null,
        bool readOnly = false,
        IApplicationLogger? logger = null,
        ProductOperationJournal? journal = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);

        _service = service;
        _configDirectory = configDirectory;
        _rootActions = rootActions;
        _readOnly = readOnly;
        _logger = logger;
        _journal = journal;
    }

    private void Journal(string operation, string message) => _ = _journal?.Record(operation, message);

    internal async Task<int> RunAsync(CliOptions options, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var operation = $"cli.{options.Command.ToString().ToLowerInvariant()}";

        if (options.Error is { } message)
        {
            _logger?.Log(LogLevel.Warning, "cli.usage: invalid command line");
            Journal(operation, "usage");
            error.WriteLine(message);
            return 2;
        }

        int code;
        try
        {
            switch (options.Command)
            {
                case CliCommand.Status:
                    code = await StatusAsync(options.Json, output, cancellationToken).ConfigureAwait(false);
                    break;
                case CliCommand.Connect:
                    code = await ChangeAsync(options.Name!, connect: true, output, cancellationToken).ConfigureAwait(false);
                    break;
                case CliCommand.Disconnect:
                    code = await ChangeAsync(options.Name!, connect: false, output, cancellationToken).ConfigureAwait(false);
                    break;
                case CliCommand.Policy:
                    code = await SetPolicyAsync(options, output, cancellationToken).ConfigureAwait(false);
                    break;
                case CliCommand.FixSysctl:
                    code = await FixSysctlAsync(output, cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    error.WriteLine("No command was requested.");
                    code = 2;
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            Journal(operation, "cancelled");
            return 1;
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Error, $"{operation}: {exception.GetType().Name}: {exception.Message}");
            Journal(operation, $"failed: {exception.GetType().Name}");
            error.WriteLine("vpn-manager: the command failed unexpectedly.");
            return 1;
        }

        Journal(operation, code == 0 ? "ok" : $"exit {code}");
        return code;
    }

    private async Task<int> StatusAsync(bool json, TextWriter output, CancellationToken cancellationToken)
    {
        var listed = await _service.ListTunnelsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var rows))
        {
            _logger?.Log(LogLevel.Warning, $"cli.status failed: {listed.Error.Code}");
            output.WriteLine(listed.Error.Message);
            return 1;
        }

        var tunnels = new List<CliTunnel>(rows.Count);
        foreach (var row in rows)
        {
            var policy = _service.GetPolicy(row.Name);
            DnsState? dns = null;
            if (row.State == TunnelState.Up)
            {
                var described = await _service.DescribeDnsAsync(row.Name, cancellationToken).ConfigureAwait(false);
                dns = described.TryGetValue(out var state) ? state : null;
            }

            tunnels.Add(new CliTunnel(
                row.Name,
                row.State.ToString(),
                row.Source.ToString(),
                row.HasConfiguration,
                row.PeerCount,
                policy.AutoReconnect,
                policy.DnsMode.ToString(),
                policy.SearchDomains,
                dns is null ? null : DnsContainmentPolicy.Classify(dns).ToString(),
                dns?.Servers ?? [],
                dns?.Domains ?? []));
        }

        var status = new CliStatus(Program.Version, _configDirectory, tunnels);
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(status, CliJsonContext.Default.CliStatus));
            return 0;
        }

        output.WriteLine($"vpn-manager {status.Version}");
        output.WriteLine($"configuration: {status.ConfigDirectory}");
        foreach (var tunnel in status.Tunnels)
        {
            output.WriteLine(
                $"{tunnel.Name}\t{tunnel.State}\t{tunnel.Source}\tauto={tunnel.AutoReconnect}\tdns={tunnel.DnsMode}\tcontainment={tunnel.DnsContainment ?? "unknown"}");
        }

        return 0;
    }

    private async Task<int> ChangeAsync(string name, bool connect, TextWriter output, CancellationToken cancellationToken)
    {
        var result = connect
            ? await _service.StartAsync(name, cancellationToken).ConfigureAwait(false)
            : await _service.StopAsync(name, cancellationToken).ConfigureAwait(false);

        if (result.TryGetValue(out var value))
        {
            output.WriteLine(value);
            return 0;
        }

        _logger?.Log(LogLevel.Warning, $"cli.{(connect ? "connect" : "disconnect")} failed: {result.Error.Code}");
        output.WriteLine(result.Error.Message);
        return 1;
    }

    private async Task<int> FixSysctlAsync(TextWriter output, CancellationToken cancellationToken)
    {
        if (_readOnly)
        {
            _logger?.Log(LogLevel.Warning, "cli.fix-sysctl refused: read-only");
            output.WriteLine("The session is read-only; --fix-sysctl is disabled.");
            return 1;
        }

        if (_rootActions is null || !_rootActions.IsAvailable)
        {
            _logger?.Log(LogLevel.Warning, "cli.fix-sysctl failed: helper-unavailable");
            output.WriteLine("The privileged helper is not installed.");
            return 1;
        }

        var applied = await _rootActions.SetSrcValidMarkAsync(cancellationToken).ConfigureAwait(false);
        if (applied.TryGetValue(out var value))
        {
            output.WriteLine(value);
            return 0;
        }

        _logger?.Log(LogLevel.Warning, $"cli.fix-sysctl failed: {applied.Error.Code}");
        output.WriteLine(applied.Error.Message);
        return 1;
    }

    private async Task<int> SetPolicyAsync(CliOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var current = _service.GetPolicy(options.Name!);
        var policy = new TunnelPolicy(
            options.AutoReconnect ?? current.AutoReconnect,
            options.DnsMode ?? current.DnsMode,
            options.DnsSearchDomains ?? current.SearchDomains);

        var saved = await _service.SetPolicyAsync(options.Name!, policy, cancellationToken).ConfigureAwait(false);
        if (saved.TryGetValue(out var value))
        {
            output.WriteLine($"{options.Name}: auto-reconnect={value.AutoReconnect} dns={value.DnsMode}");
            return 0;
        }

        _logger?.Log(LogLevel.Warning, $"cli.policy failed: {saved.Error.Code}");
        output.WriteLine(saved.Error.Message);
        return 1;
    }
}
