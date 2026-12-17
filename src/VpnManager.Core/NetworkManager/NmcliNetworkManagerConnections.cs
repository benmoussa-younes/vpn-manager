using System.Globalization;
using System.Net;
using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.Process;
using VpnManager.Core.Validation;

namespace VpnManager.Core.NetworkManager;

public sealed class NmcliNetworkManagerConnections : INetworkManagerConnections
{
    private const string Executable = "nmcli";

    private readonly IProcessRunner _runner;

    private readonly object _detailGate = new();
    private readonly Dictionary<string, NetworkManagerConnection> _detailCache = new(StringComparer.Ordinal);

    public NmcliNetworkManagerConnections(IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Result<IReadOnlyList<NetworkManagerConnection>>> ListWireGuardConnectionsAsync(CancellationToken cancellationToken = default)
    {
        var listed = await RunAsync(["-t", "-f", "NAME,TYPE,ACTIVE", "connection", "show"], cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var output))
        {
            return Result<IReadOnlyList<NetworkManagerConnection>>.Failure(listed.Error);
        }

        var entries = NetworkManagerConnectionParser.ParseConnectionList(output)
            .Where(entry => string.Equals(entry.Type, "wireguard", StringComparison.Ordinal))
            .Where(entry => IsSafeConnectionName(entry.Name))
            .ToArray();

        var connections = new List<NetworkManagerConnection>(entries.Length);
        var pending = new List<NetworkManagerConnectionEntry>();

        foreach (var entry in entries)
        {
            NetworkManagerConnection? cached;
            lock (_detailGate)
            {
                _detailCache.TryGetValue(entry.Name, out cached);
            }

            if (cached is not null)
            {
                connections.Add(cached with { IsActive = entry.IsActive });
            }
            else
            {
                pending.Add(entry);
            }
        }

        if (pending.Count > 0)
        {
            var details = await Task.WhenAll(pending.Select(entry => ReadDetailAsync(entry, cancellationToken))).ConfigureAwait(false);
            for (var index = 0; index < details.Length; index++)
            {
                if (!details[index].TryGetValue(out var connection))
                {
                    return Result<IReadOnlyList<NetworkManagerConnection>>.Failure(details[index].Error);
                }

                lock (_detailGate)
                {
                    _detailCache[connection.Name] = connection;
                }

                connections.Add(connection);
            }
        }

        return Result<IReadOnlyList<NetworkManagerConnection>>.Success(connections);
    }

    private async Task<Result<NetworkManagerConnection>> ReadDetailAsync(
        NetworkManagerConnectionEntry entry,
        CancellationToken cancellationToken)
    {
        if (!IsSafeConnectionName(entry.Name))
        {
            return Result<NetworkManagerConnection>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(entry.Name));
        }

        var detail = await RunAsync(
            ["-t", "-f", "connection.permissions,connection.interface-name", "connection", "show", entry.Name],
            cancellationToken).ConfigureAwait(false);
        if (!detail.TryGetValue(out var detailOutput))
        {
            return Result<NetworkManagerConnection>.Failure(detail.Error);
        }

        var interfaceName = NetworkManagerConnectionParser.ReadProperty(detailOutput, "connection.interface-name") ?? entry.Name;
        var permissions = NetworkManagerConnectionParser.ReadPermissions(detailOutput);
        return Result<NetworkManagerConnection>.Success(new NetworkManagerConnection(entry.Name, interfaceName, entry.IsActive, permissions));
    }

    public async Task<Result<string>> EnsureAsync(
        string connectionName,
        string interfaceName,
        string configPath,
        string owner,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
        ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);

        if (!IsSafeConnectionName(connectionName) || !IsSafeConnectionName(interfaceName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        if (configPath.StartsWith('-') || configPath.Contains('\0', StringComparison.Ordinal))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidPath(configPath));
        }

        Invalidate(connectionName);

        var listed = await ListWireGuardConnectionsAsync(cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var connections))
        {
            return Result<string>.Failure(listed.Error);
        }

        var existing = connections.FirstOrDefault(connection =>
            string.Equals(connection.Name, connectionName, StringComparison.Ordinal) ||
            string.Equals(connection.InterfaceName, interfaceName, StringComparison.Ordinal));
        if (existing is not null && !existing.IsOwnedBy(owner))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        if (existing is { IsActive: true })
        {
            return Result<string>.Success(existing.Name);
        }

        if (existing is not null)
        {
            var deleted = await DeleteAsync(existing.Name, cancellationToken).ConfigureAwait(false);
            if (!deleted.IsSuccess)
            {
                return deleted;
            }
        }

        var imported = await RunAsync(["connection", "import", "type", "wireguard", "file", configPath], cancellationToken).ConfigureAwait(false);
        if (!imported.TryGetValue(out _))
        {
            return Result<string>.Failure(imported.Error);
        }

        var stem = Path.GetFileNameWithoutExtension(configPath);
        if (!IsSafeConnectionName(stem))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(stem));
        }

        var modified = await RunAsync(
            [
                "connection", "modify", stem,
                "connection.id", connectionName,
                "connection.interface-name", interfaceName,
                "connection.autoconnect", "no",
                "connection.permissions", string.Concat("user:", owner),
            ],
            cancellationToken).ConfigureAwait(false);

        return modified.TryGetValue(out _)
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(modified.Error);
    }

    public async Task<Result<string>> SetAutoConnectAsync(
        string connectionName,
        bool autoConnect,
        int priority,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);

        if (!IsSafeConnectionName(connectionName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        if (priority is < -999 or > 999)
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidPriority(priority));
        }

        Invalidate(connectionName);

        var arguments = new[]
        {
            "connection", "modify", connectionName,
            "connection.autoconnect", autoConnect ? "yes" : "no",
            "connection.autoconnect-priority", priority.ToString(CultureInfo.InvariantCulture),
        };

        var result = await RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out _)
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(result.Error);
    }

    public async Task<Result<string>> ApplyDnsAsync(
        string connectionName,
        IReadOnlyList<string> dnsEntries,
        IReadOnlyList<string> searchDomains,
        NetworkManagerDnsMode mode,
        bool includeIpv6 = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
        ArgumentNullException.ThrowIfNull(dnsEntries);
        ArgumentNullException.ThrowIfNull(searchDomains);

        if (!IsSafeConnectionName(connectionName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        var ipv4 = new List<string>();
        var ipv6 = new List<string>();
        var search = new List<string>();

        foreach (var entry in dnsEntries)
        {
            if (!NetworkText.IsValidDnsEntry(entry))
            {
                return Result<string>.Failure(WireGuardErrors.Validation(
                    WireGuardErrorCodes.DnsInvalid,
                    $"DNS entry '{entry}' is not a usable address, host name or routing domain."));
            }

            if (IPAddress.TryParse(entry, out var address))
            {
                (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? ipv4 : ipv6).Add(entry);
            }
            else
            {
                search.Add(entry);
            }
        }

        foreach (var domain in searchDomains)
        {
            if (!NetworkText.IsValidDnsEntry(domain))
            {
                return Result<string>.Failure(WireGuardErrors.Validation(
                    WireGuardErrorCodes.DnsInvalid,
                    $"Search domain '{domain}' is not a usable host name or routing domain."));
            }

            search.Add(domain);
        }

        var domains = search.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (mode == NetworkManagerDnsMode.Split)
        {
            domains = domains
                .Select(domain => domain.StartsWith('~') ? domain : string.Concat("~", domain))
                .ToList();
        }

        if (includeIpv6)
        {
            var method = await RunAsync(
                ["-g", "ipv6.method", "connection", "show", connectionName],
                cancellationToken).ConfigureAwait(false);
            if (method.TryGetValue(out var value)
                && (string.Equals(value.Trim(), "disabled", StringComparison.Ordinal)
                    || string.Equals(value.Trim(), "ignore", StringComparison.Ordinal)))
            {
                includeIpv6 = false;
            }
        }

        Invalidate(connectionName);

        var arguments = new List<string> { "connection", "modify", connectionName };

        if (mode == NetworkManagerDnsMode.System)
        {
            arguments.AddRange(
            [
                "ipv4.dns", string.Empty,
                "ipv4.dns-search", string.Empty,
                "ipv4.ignore-auto-dns", "no",
                "ipv4.dns-priority", "0",
                "connection.dns-over-tls", "-1",
            ]);

            if (includeIpv6)
            {
                arguments.AddRange(
                [
                    "ipv6.dns", string.Empty,
                    "ipv6.dns-search", string.Empty,
                    "ipv6.ignore-auto-dns", "no",
                    "ipv6.dns-priority", "0",
                ]);
            }
        }
        else
        {
            arguments.AddRange(
            [
                "ipv4.dns", string.Join(',', ipv4),
                "ipv4.dns-search", string.Join(',', domains),
                "ipv4.ignore-auto-dns", "yes",
                "ipv4.dns-priority", "-50",
                "connection.dns-over-tls", "0",
            ]);

            if (includeIpv6)
            {
                arguments.AddRange(
                [
                    "ipv6.dns", string.Join(',', ipv6),
                    "ipv6.dns-search", string.Join(',', domains),
                    "ipv6.ignore-auto-dns", "yes",
                    "ipv6.dns-priority", "-50",
                ]);
            }
        }

        var result = await RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out _)
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(result.Error);
    }

    public async Task<Result<string>> ReapplyAsync(string deviceName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        if (!IsSafeConnectionName(deviceName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(deviceName));
        }

        var result = await RunAsync(["device", "reapply", deviceName], cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out _)
            ? Result<string>.Success(deviceName)
            : Result<string>.Failure(result.Error);
    }

    public async Task<Result<string>> SetConnectionIdAsync(
        string connectionName,
        string newConnectionName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
        ArgumentException.ThrowIfNullOrWhiteSpace(newConnectionName);

        if (!IsSafeConnectionName(connectionName) || !IsSafeConnectionName(newConnectionName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        Invalidate(connectionName);
        Invalidate(newConnectionName);

        var result = await RunAsync(
            ["connection", "modify", connectionName, "connection.id", newConnectionName],
            cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out _)
            ? Result<string>.Success(newConnectionName)
            : Result<string>.Failure(result.Error);
    }

    public Task<Result<string>> ActivateAsync(string connectionName, CancellationToken cancellationToken = default) =>
        ChangeStateAsync("up", connectionName, cancellationToken);

    public Task<Result<string>> DeactivateAsync(string connectionName, CancellationToken cancellationToken = default) =>
        ChangeStateAsync("down", connectionName, cancellationToken);

    public async Task<Result<string>> DeleteAsync(string connectionName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);

        if (!IsSafeConnectionName(connectionName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        Invalidate(connectionName);

        var result = await RunAsync(["connection", "delete", connectionName], cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out _)
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(result.Error);
    }

    private static bool IsSafeConnectionName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name[0] != '-' &&
        !name.Any(char.IsControl);

    private void Invalidate(string connectionName)
    {
        lock (_detailGate)
        {
            _detailCache.Remove(connectionName);
        }
    }

    private async Task<Result<string>> ChangeStateAsync(string verb, string connectionName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);

        if (!IsSafeConnectionName(connectionName))
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerInvalidConnection(connectionName));
        }

        var result = await RunAsync(["connection", verb, connectionName], cancellationToken).ConfigureAwait(false);
        if (!result.TryGetValue(out _))
        {
            return Result<string>.Failure(result.Error);
        }

        var listed = await RunAsync(["-t", "-f", "NAME,TYPE,ACTIVE", "connection", "show"], cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var output))
        {
            return Result<string>.Failure(listed.Error);
        }

        var activate = string.Equals(verb, "up", StringComparison.Ordinal);
        var entry = NetworkManagerConnectionParser
            .ParseConnectionList(output)
            .FirstOrDefault(item => string.Equals(item.Name, connectionName, StringComparison.Ordinal));
        var active = entry?.IsActive ?? false;
        return active == activate
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(WireGuardErrors.NetworkManagerStateUnchanged(connectionName, activate));
    }

    private async Task<Result<string>> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var request = new ProcessRequest(Executable, arguments);
        ProcessResult result;

        try
        {
            result = await _runner.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerUnavailable());
        }

        if (!result.Started)
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerUnavailable());
        }

        if (result.ExitCode == 0)
        {
            return Result<string>.Success(result.StandardOutput);
        }

        return IsAuthorizationFailure(result.StandardError)
            ? Result<string>.Failure(WireGuardErrors.NetworkManagerUnauthorized())
            : Result<string>.Failure(WireGuardErrors.NetworkManagerFailed(Describe(arguments), result.ExitCode, result.StandardError));
    }

    private static bool IsAuthorizationFailure(string standardError) =>
        standardError.Contains("Insufficient privileges", StringComparison.OrdinalIgnoreCase)
        || standardError.Contains("Not authorized", StringComparison.OrdinalIgnoreCase);

    private static string Describe(IReadOnlyList<string> arguments) =>
        string.Join(' ', new[] { Executable }.Concat(arguments));
}
