using System.Net;
using Core.Results;
using VpnManager.Core.Configuration;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Runtime;
using VpnManager.Core.State;
using VpnManager.Core.Storage;
using VpnManager.Core.Validation;

namespace VpnManager.Core.Services;

public sealed class TunnelService
{
    private readonly IWireGuardConfigStore _store;
    private readonly IWireGuardRuntimeInspector _runtime;
    private readonly TunnelScope _scope;
    private readonly IApplicationStateStore? _stateStore;
    private readonly INetworkManagerConnections? _networkManager;
    private readonly string? _networkManagerOwner;
    private readonly IDnsStateReader? _dnsStateReader;
    private readonly IConfigFileSystem? _fileSystem;
    private readonly string _importDirectory;
    private readonly bool _readOnly;
    private HashSet<string> _networkManagerNames = new(StringComparer.Ordinal);
    private Dictionary<string, string> _networkManagerInterfaces = new(StringComparer.Ordinal);

    public TunnelService(
        IWireGuardConfigStore store,
        IWireGuardRuntimeInspector runtime,
        TunnelScope scope = TunnelScope.System,
        IApplicationStateStore? stateStore = null,
        INetworkManagerConnections? networkManager = null,
        string? networkManagerOwner = null,
        bool readOnly = false,
        IDnsStateReader? dnsStateReader = null,
        IConfigFileSystem? fileSystem = null,
        string? importDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(runtime);

        _store = store;
        _runtime = runtime;
        _scope = scope;
        _stateStore = stateStore;
        _networkManager = networkManager;
        _networkManagerOwner = networkManagerOwner;
        _readOnly = readOnly;
        _dnsStateReader = dnsStateReader;
        _fileSystem = fileSystem;
        _importDirectory = importDirectory
            ?? Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")
            ?? Path.Combine(Path.GetTempPath(), string.Concat("vpn-manager-", Environment.UserName));
    }

    public string ConfigDirectory => _store.ConfigDirectory;

    public async Task<Result<IReadOnlyList<TunnelSummary>>> ListTunnelsAsync(bool reconcile = false, CancellationToken cancellationToken = default)
    {
        var configured = _store.ListTunnelNames();
        var runtime = await _runtime.ListInterfaceNamesAsync(cancellationToken).ConfigureAwait(false);

        var configuredNames = configured.TryGetValue(out var names) ? names : null;
        IReadOnlyList<string>? runtimeNames = runtime.TryGetValue(out var interfaces) ? interfaces : null;

        if (configuredNames is null && runtimeNames is null)
        {
            return Result<IReadOnlyList<TunnelSummary>>.Failure(configured.Error);
        }

        var known = KnownTunnels();
        var displayNames = DisplayNames();

        var all = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in configuredNames ?? [])
        {
            all.Add(name);
        }

        foreach (var name in runtimeNames ?? [])
        {
            all.Add(name);
        }

        if (configuredNames is null)
        {
            foreach (var name in known.Keys)
            {
                all.Add(name);
            }
        }
        else if (reconcile)
        {
            Reconcile(configuredNames);
        }

        var networkManagerConnections = await ListNetworkManagerAsync(cancellationToken).ConfigureAwait(false);
        CacheNetworkManager(networkManagerConnections);
        var networkManagerByInterface = new Dictionary<string, NetworkManagerConnection>(StringComparer.Ordinal);
        foreach (var connection in networkManagerConnections)
        {
            networkManagerByInterface.TryAdd(connection.InterfaceName, connection);
        }

        var storeNote = configuredNames is null ? configured.Error.Message : null;
        var networkManagerByName = new Dictionary<string, NetworkManagerConnection>(StringComparer.Ordinal);
        foreach (var connection in networkManagerConnections)
        {
            networkManagerByName.TryAdd(connection.Name, connection);
        }

        var rows = new List<TunnelSummary>(all.Count + networkManagerConnections.Count);
        var represented = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in all)
        {
            var connection = networkManagerByName.TryGetValue(name, out var byName)
                ? byName
                : networkManagerByInterface.GetValueOrDefault(name);
            var hasConfiguration = configuredNames?.Contains(name, StringComparer.Ordinal) ?? known.ContainsKey(name);

            if (!hasConfiguration && connection is not null)
            {
                rows.Add(ForeignRow(connection, runtimeNames, displayNames.GetValueOrDefault(connection.Name)));
                represented.Add(connection.Name);
                continue;
            }

            var peerCount = 0;
            int? listenPort = null;
            string? note = storeNote;

            if (hasConfiguration && configuredNames is not null)
            {
                var read = _store.Read(name);
                if (read.TryGetValue(out var text))
                {
                    var parsed = WireGuardConfigParser.Parse(name, text);
                    if (parsed.TryGetValue(out var configuration))
                    {
                        peerCount = configuration.Peers.Count;
                        listenPort = configuration.Interface.ListenPort;
                    }
                    else
                    {
                        note = parsed.Error.Message;
                    }
                }
                else
                {
                    note = read.Error.Message;
                }
            }
            else if (hasConfiguration && known.TryGetValue(name, out var entry))
            {
                peerCount = entry.PeerCount;
                listenPort = entry.ListenPort;
                note = entry.Verified ? null : "Not verified yet; authenticate to confirm it still exists.";
            }

            var state = runtimeNames is not null
                ? runtimeNames.Contains(name, StringComparer.Ordinal) || connection?.IsActive == true
                    ? TunnelState.Up
                    : TunnelState.Down
                : connection is not null
                    ? connection.IsActive ? TunnelState.Up : TunnelState.Down
                    : TunnelState.Unknown;

            rows.Add(new TunnelSummary(name, state, hasConfiguration, peerCount, listenPort, note, DisplayName: displayNames.GetValueOrDefault(name)));
            represented.Add(name);
            if (connection is not null)
            {
                represented.Add(connection.Name);
            }
        }

        foreach (var connection in networkManagerConnections)
        {
            if (represented.Contains(connection.Name))
            {
                continue;
            }

            rows.Add(ForeignRow(connection, runtimeNames, displayNames.GetValueOrDefault(connection.Name)));
            represented.Add(connection.Name);
        }

        rows.Sort(static (left, right) => string.Compare(left.DisplayName ?? left.Name, right.DisplayName ?? right.Name, StringComparison.OrdinalIgnoreCase));
        return Result<IReadOnlyList<TunnelSummary>>.Success(rows);
    }

    private static TunnelSummary ForeignRow(NetworkManagerConnection connection, IReadOnlyList<string>? runtimeNames, string? displayName)
    {
        var isUp = connection.IsActive
            || (runtimeNames?.Contains(connection.InterfaceName, StringComparer.Ordinal) ?? false);

        return new TunnelSummary(
            connection.Name,
            isUp ? TunnelState.Up : TunnelState.Down,
            true,
            0,
            null,
            "Managed by NetworkManager",
            TunnelSource.NetworkManager,
            displayName);
    }

    private async Task<Result<IReadOnlyList<NetworkManagerConnection>>> TryListNetworkManagerAsync(CancellationToken cancellationToken)
    {
        if (_networkManager is null)
        {
            return Result<IReadOnlyList<NetworkManagerConnection>>.Success([]);
        }

        var listed = await _networkManager.ListWireGuardConnectionsAsync(cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var connections))
        {
            return Result<IReadOnlyList<NetworkManagerConnection>>.Failure(listed.Error);
        }

        var owned = _networkManagerOwner is null
            ? connections
            : connections.Where(connection => connection.IsOwnedBy(_networkManagerOwner)).ToArray();
        return Result<IReadOnlyList<NetworkManagerConnection>>.Success(owned);
    }

    private async Task<IReadOnlyList<NetworkManagerConnection>> ListNetworkManagerAsync(CancellationToken cancellationToken)
    {
        var listed = await TryListNetworkManagerAsync(cancellationToken).ConfigureAwait(false);
        return listed.TryGetValue(out var connections) ? connections : [];
    }

    private string EffectiveId(string name)
    {
        var displayNames = DisplayNames();
        return displayNames.TryGetValue(name, out var displayName) && displayName.Length > 0
            ? displayName
            : name;
    }

    private async Task<NetworkManagerConnection?> FindNetworkManagerConnectionAsync(string name, CancellationToken cancellationToken)
    {
        var found = await TryFindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var connection) ? connection : null;
    }

    private async Task<Result<NetworkManagerConnection?>> TryFindNetworkManagerConnectionAsync(string name, CancellationToken cancellationToken)
    {
        if (_networkManager is null)
        {
            return Result<NetworkManagerConnection?>.Success(null);
        }

        var listed = await TryListNetworkManagerAsync(cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var connections))
        {
            return Result<NetworkManagerConnection?>.Failure(listed.Error);
        }

        CacheNetworkManager(connections);
        var effectiveId = EffectiveId(name);
        return Result<NetworkManagerConnection?>.Success(connections.FirstOrDefault(connection =>
            string.Equals(connection.Name, effectiveId, StringComparison.Ordinal) ||
            string.Equals(connection.InterfaceName, name, StringComparison.Ordinal)));
    }

    private void CacheNetworkManager(IReadOnlyList<NetworkManagerConnection> connections)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var interfaces = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var connection in connections)
        {
            names.Add(connection.Name);
            interfaces[connection.Name] = connection.InterfaceName;
        }

        _networkManagerNames = names;
        _networkManagerInterfaces = interfaces;
    }

    public string ResolveInterfaceName(string tunnelName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tunnelName);
        return _networkManagerInterfaces.TryGetValue(tunnelName, out var interfaceName) ? interfaceName : tunnelName;
    }

    private Dictionary<string, TunnelStateEntry> KnownTunnels()
    {
        if (_stateStore is null || !_stateStore.Load().TryGetValue(out var state))
        {
            return new Dictionary<string, TunnelStateEntry>(StringComparer.Ordinal);
        }

        return state.Tunnels
            .Where(entry => entry.Scope == _scope)
            .ToDictionary(entry => entry.Name, StringComparer.Ordinal);
    }

    private Dictionary<string, string> DisplayNames()
    {
        if (_stateStore is null || !_stateStore.Load().TryGetValue(out var state))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return state.DisplayNames;
    }

    private void Reconcile(IReadOnlyList<string> configuredNames)
    {
        if (_stateStore is null || !_stateStore.Load().TryGetValue(out var state))
        {
            return;
        }

        var otherScopes = state.Tunnels.Where(entry => entry.Scope != _scope);

        var reconciled = configuredNames
            .Select(name => state.Tunnels.FirstOrDefault(entry => entry.Scope == _scope && string.Equals(entry.Name, name, StringComparison.Ordinal))
                ?? CreateEntry(name))
            .Select(entry => entry with { Verified = true })
            .OrderBy(entry => entry.Name, StringComparer.Ordinal)
            .ToArray();

        var next = otherScopes.Concat(reconciled).ToArray();
        if (state.Tunnels.SequenceEqual(next))
        {
            return;
        }

        _ = _stateStore.Save(state with { Tunnels = next });
    }

    private TunnelStateEntry CreateEntry(string name) => new()
    {
        Name = name,
        Scope = _scope,
        Source = "unknown",
        DnsMode = DeriveDnsMode(name),
    };

    private void Remember(TunnelConfiguration configuration, string source)
    {
        if (_stateStore is null || !_stateStore.Load().TryGetValue(out var state))
        {
            return;
        }

        var existing = state.Tunnels.FirstOrDefault(entry => entry.Scope == _scope && string.Equals(entry.Name, configuration.Name, StringComparison.Ordinal));
        var entry = new TunnelStateEntry
        {
            Name = configuration.Name,
            Scope = _scope,
            Source = existing?.Source ?? source,
            PeerCount = configuration.Peers.Count,
            ListenPort = configuration.Interface.ListenPort,
            UpdatedAt = DateTimeOffset.UtcNow,
            Verified = true,
            AutoReconnect = existing?.AutoReconnect ?? true,
            DnsMode = existing?.DnsMode ?? PolicyDefaults.DnsMode(configuration),
            DnsSearchDomains = existing?.DnsSearchDomains ?? [],
        };

        var tunnels = state.Tunnels
            .Where(other => !(other.Scope == _scope && string.Equals(other.Name, entry.Name, StringComparison.Ordinal)))
            .Append(entry)
            .OrderBy(other => other.Name, StringComparer.Ordinal)
            .ToArray();

        _ = _stateStore.Save(state with { Tunnels = tunnels });
    }

    private void Forget(string name)
    {
        if (_stateStore is null || !_stateStore.Load().TryGetValue(out var state))
        {
            return;
        }

        var tunnels = state.Tunnels
            .Where(entry => !(entry.Scope == _scope && string.Equals(entry.Name, name, StringComparison.Ordinal)))
            .ToArray();

        var displayNames = new Dictionary<string, string>(state.DisplayNames, StringComparer.Ordinal);
        displayNames.Remove(name);

        _ = _stateStore.Save(state with { Tunnels = tunnels, DisplayNames = displayNames });
    }

    public Result<TunnelConfiguration> LoadConfiguration(string name)
    {
        var exists = _store.Exists(name);
        if (exists.TryGetValue(out var hasFile) && hasFile)
        {
            var text = _store.Read(name);
            return text.TryGetValue(out var content)
                ? WireGuardConfigParser.Parse(name, content)
                : Result<TunnelConfiguration>.Failure(text.Error);
        }

        return _networkManagerNames.Contains(name)
            ? Result<TunnelConfiguration>.Failure(WireGuardErrors.NetworkManagerManaged(name))
            : Result<TunnelConfiguration>.Failure(WireGuardErrors.ConfigNotFound(name));
    }

    public static string Render(TunnelConfiguration configuration) => WireGuardConfigWriter.Write(configuration);

    public async Task<Result<string>> SetDisplayName(
        string name,
        string? displayName,
        CancellationToken cancellationToken = default)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(SetDisplayName)));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Result<string>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.TunnelNameEmpty,
                "A tunnel name is required to rename it."));
        }

        var trimmed = displayName?.Trim() ?? string.Empty;
        if (trimmed.Length > 64)
        {
            return Result<string>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.DisplayNameInvalid,
                "A display name is at most 64 characters."));
        }

        if (trimmed.StartsWith('-') || trimmed.Any(char.IsControl))
        {
            return Result<string>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.DisplayNameInvalid,
                "A display name must not start with '-' or contain control characters."));
        }

        if (_stateStore is null || !_stateStore.Load().TryGetValue(out var state))
        {
            return Result<string>.Failure(WireGuardErrors.StateUnavailable());
        }

        var effectiveId = trimmed.Length == 0 || string.Equals(trimmed, name, StringComparison.Ordinal)
            ? name
            : trimmed;
        var names = new Dictionary<string, string>(state.DisplayNames, StringComparer.Ordinal);

        var configured = _store.ListTunnelNames();
        var others = (configured.IsSuccess ? configured.Value : [])
            .Concat(state.Tunnels.Where(entry => entry.Scope == _scope).Select(entry => entry.Name))
            .Where(other => !string.Equals(other, name, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal);
        foreach (var other in others)
        {
            var otherId = names.TryGetValue(other, out var alias) && alias.Length > 0 ? alias : other;
            if (string.Equals(otherId, effectiveId, StringComparison.Ordinal))
            {
                return Result<string>.Failure(WireGuardErrors.Validation(
                    WireGuardErrorCodes.DisplayNameInvalid,
                    $"The display name '{effectiveId}' is already used by '{other}'."));
            }
        }

        NetworkManagerConnection? owned = null;
        var needsRename = false;
        if (_networkManager is not null)
        {
            var found = await TryFindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
            if (!found.IsSuccess)
            {
                return Result<string>.Failure(found.Error);
            }

            owned = found.Value;
            if (owned is not null)
            {
                if (_networkManagerOwner is { } owner && !owned.IsOwnedBy(owner))
                {
                    return Result<string>.Failure(WireGuardErrors.NetworkManagerManaged(name));
                }

                var listed = await _networkManager.ListWireGuardConnectionsAsync(cancellationToken).ConfigureAwait(false);
                if (listed.TryGetValue(out var connections) &&
                    connections.Any(other =>
                        string.Equals(other.Name, effectiveId, StringComparison.Ordinal) &&
                        !string.Equals(other.InterfaceName, name, StringComparison.Ordinal)))
                {
                    return Result<string>.Failure(WireGuardErrors.Validation(
                        WireGuardErrorCodes.DisplayNameInvalid,
                        $"A NetworkManager connection is already named '{effectiveId}'."));
                }

                needsRename = !string.Equals(owned.Name, effectiveId, StringComparison.Ordinal);
            }
        }

        if (effectiveId == name)
        {
            names.Remove(name);
        }
        else
        {
            names[name] = effectiveId;
        }

        var saved = _stateStore.Save(state with { DisplayNames = names });
        if (!saved.IsSuccess)
        {
            return Result<string>.Failure(saved.Error);
        }

        if (owned is not null && needsRename)
        {
            var renamed = await _networkManager!
                .SetConnectionIdAsync(owned.Name, effectiveId, cancellationToken)
                .ConfigureAwait(false);
            if (!renamed.IsSuccess)
            {
                _ = _stateStore.Save(state with { DisplayNames = state.DisplayNames });
                return Result<string>.Failure(renamed.Error);
            }
        }

        return Result<string>.Success(effectiveId);
    }

    public static Result<TunnelConfiguration> Validate(TunnelConfiguration configuration) => TunnelValidator.Validate(configuration);

    public Result<string> Create(TunnelConfiguration configuration)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(Create)));
        }

        var validated = TunnelValidator.Validate(configuration);
        if (!validated.TryGetValue(out var value))
        {
            return Result<string>.Failure(validated.Error);
        }

        var exists = _store.Exists(value.Name);
        if (exists.TryGetValue(out var alreadyExists) && alreadyExists)
        {
            return Result<string>.Failure(WireGuardErrors.ConfigExists(value.Name));
        }

        var written = _store.Write(value.Name, WireGuardConfigWriter.Write(value));
        if (written.IsSuccess)
        {
            Remember(value, "created");
        }

        return written;
    }

    public Result<string> Update(TunnelConfiguration configuration)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(Update)));
        }

        var validated = TunnelValidator.Validate(configuration);
        if (!validated.TryGetValue(out var value))
        {
            return Result<string>.Failure(validated.Error);
        }

        var exists = _store.Exists(value.Name);
        if (!exists.TryGetValue(out var alreadyExists))
        {
            return Result<string>.Failure(exists.Error);
        }

        if (!alreadyExists)
        {
            return Result<string>.Failure(WireGuardErrors.ConfigNotFound(value.Name));
        }

        if (IsImported(value.Name))
        {
            return Result<string>.Failure(ImportedProfileImmutable(value.Name));
        }

        var written = _store.Write(value.Name, WireGuardConfigWriter.Write(value));
        if (written.IsSuccess)
        {
            Remember(value, "created");
        }

        return written;
    }

    public async Task<Result<string>> DeleteAsync(string name, CancellationToken cancellationToken = default)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(DeleteAsync)));
        }

        if (!TunnelNameRules.IsValid(name))
        {
            return Result<string>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.TunnelNameInvalid,
                $"'{name}' is not a usable tunnel name."));
        }

        var exists = _store.Exists(name);
        if (!exists.TryGetValue(out var hasFile) || !hasFile)
        {
            var connection = await FindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
            return Result<string>.Failure(connection is not null
                ? WireGuardErrors.NetworkManagerManaged(name)
                : WireGuardErrors.ConfigNotFound(name));
        }

        var runtime = await _runtime.ListInterfaceNamesAsync(cancellationToken).ConfigureAwait(false);
        if (runtime.TryGetValue(out var names) && names.Contains(name, StringComparer.Ordinal))
        {
            return Result<string>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.TunnelAlreadyUp,
                $"Tunnel '{name}' is up; stop it before deleting its configuration."));
        }

        var deleted = _store.Delete(name);
        if (deleted.IsSuccess)
        {
            if (_networkManager is not null)
            {
                var owned = await FindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
                if (owned is not null && string.Equals(owned.Name, EffectiveId(name), StringComparison.Ordinal))
                {
                    _ = await _networkManager.DeleteAsync(owned.Name, cancellationToken).ConfigureAwait(false);
                }
            }

            Forget(name);
        }

        return deleted;
    }

    public async Task<Result<string>> StartAsync(string name, CancellationToken cancellationToken = default)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(StartAsync)));
        }

        if (_networkManager is null)
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerUnavailable());
        }

        var listed = await ListTunnelsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (listed.TryGetValue(out var rows))
        {
            var active = rows.FirstOrDefault(row => row.State == TunnelState.Up
                && !string.Equals(row.Name, name, StringComparison.Ordinal));
            if (active is not null)
            {
                return Result<string>.Failure(WireGuardErrors.TunnelAlreadyConnected(active.DisplayName ?? active.Name, name));
            }
        }

        var ensured = await EnsureNetworkManagerAsync(name, cancellationToken).ConfigureAwait(false);
        if (!ensured.IsSuccess)
        {
            return Result<string>.Failure(ensured.Error);
        }

        var connection = await FindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
        return await _networkManager
            .ActivateAsync(connection?.Name ?? name, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Result<string>> StopAsync(string name, CancellationToken cancellationToken = default)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(StopAsync)));
        }

        if (_networkManager is null)
        {
            return Result<string>.Failure(WireGuardErrors.NetworkManagerUnavailable());
        }

        var found = await TryFindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
        if (!found.IsSuccess)
        {
            return Result<string>.Failure(found.Error);
        }

        var connection = found.Value;
        var connectionId = connection?.Name ?? name;

        var hasFileResult = _store.Exists(name);
        var hasFile = hasFileResult.TryGetValue(out var fileExists) && fileExists;
        if (connection is null && !hasFile)
        {
            return Result<string>.Failure(WireGuardErrors.ConfigNotFound(name));
        }

        var down = connection is null || !connection.IsActive
            ? Result<string>.Success(connectionId)
            : await _networkManager.DeactivateAsync(connectionId, cancellationToken).ConfigureAwait(false);

        if (down.IsSuccess &&
            connection is not null &&
            hasFile)
        {
            _ = await _networkManager
                .SetAutoConnectAsync(connectionId, autoConnect: false, priority: 0, cancellationToken)
                .ConfigureAwait(false);
        }

        return down;
    }

    public bool IsImported(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var exists = _store.Exists(name);
        if (!exists.TryGetValue(out var hasFile) || !hasFile)
        {
            return false;
        }

        return !IsCreated(KnownTunnels().GetValueOrDefault(name));
    }

    private static bool IsCreated(TunnelStateEntry? entry) =>
        entry is not null && string.Equals(entry.Source, "created", StringComparison.Ordinal);

    private static CoreError ImportedProfileImmutable(string name) =>
        WireGuardErrors.Configuration(
            WireGuardErrorCodes.ProfileImportedImmutable,
            $"'{name}' was imported, so its configuration is read-only; fix the file and import it again.");

    public TunnelPolicy GetPolicy(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var entry = KnownTunnels().GetValueOrDefault(name);
        if (entry is null)
        {
            return new TunnelPolicy(AutoReconnect: true, DeriveDnsMode(name), []);
        }

        return !IsCreated(entry) && HasConfiguration(name)
            ? new TunnelPolicy(entry.AutoReconnect, DeriveDnsMode(name), [])
            : new TunnelPolicy(entry.AutoReconnect, entry.DnsMode, entry.DnsSearchDomains);
    }

    private bool HasConfiguration(string name)
    {
        var exists = _store.Exists(name);
        return exists.TryGetValue(out var present) && present;
    }

    public TunnelPolicy GetPolicy(string name, TunnelConfiguration configuration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(configuration);

        var entry = KnownTunnels().GetValueOrDefault(name);
        if (entry is null)
        {
            return new TunnelPolicy(AutoReconnect: true, PolicyDefaults.DnsMode(configuration), []);
        }

        return !IsCreated(entry)
            ? new TunnelPolicy(entry.AutoReconnect, PolicyDefaults.DnsMode(configuration), [])
            : new TunnelPolicy(entry.AutoReconnect, entry.DnsMode, entry.DnsSearchDomains);
    }

    public Result<TunnelRoutingMode> RoutingMode(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var read = _store.Read(name);
        if (!read.TryGetValue(out var text))
        {
            return Result<TunnelRoutingMode>.Failure(read.Error);
        }

        var parsed = WireGuardConfigParser.Parse(name, text);
        return parsed.TryGetValue(out var configuration)
            ? Result<TunnelRoutingMode>.Success(RoutingModeConvergence.Detect(configuration))
            : Result<TunnelRoutingMode>.Failure(parsed.Error);
    }

    private NetworkManagerDnsMode DeriveDnsMode(string name)
    {
        var read = _store.Read(name);
        return read.TryGetValue(out var text) && WireGuardConfigParser.Parse(name, text).TryGetValue(out var configuration)
            ? PolicyDefaults.DnsMode(configuration)
            : NetworkManagerDnsMode.Profile;
    }

    public async Task<Result<TunnelPolicy>> SetPolicyAsync(
        string name,
        TunnelPolicy policy,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(policy);

        if (_readOnly)
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.ReadOnly(nameof(SetPolicyAsync)));
        }

        if (!TunnelNameRules.IsValid(name))
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.TunnelNameInvalid,
                $"'{name}' is not a usable tunnel name."));
        }

        if (!Enum.IsDefined(policy.DnsMode))
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.DnsInvalid,
                $"'{policy.DnsMode}' is not a supported DNS mode."));
        }

        foreach (var domain in policy.SearchDomains)
        {
            if (!NetworkText.IsValidDnsEntry(domain))
            {
                return Result<TunnelPolicy>.Failure(WireGuardErrors.Validation(
                    WireGuardErrorCodes.DnsInvalid,
                    $"Search domain '{domain}' is not a usable host name or routing domain."));
            }
        }

        if (policy.DnsMode == NetworkManagerDnsMode.Split && policy.SearchDomains.Count == 0)
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.DnsInvalid,
                "Split DNS needs at least one routing domain; list the domains first."));
        }

        var hasFile = _store.Exists(name);
        var connection = await FindNetworkManagerConnectionAsync(name, cancellationToken).ConfigureAwait(false);
        if ((!hasFile.IsSuccess || !hasFile.Value) && connection is null)
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.ConfigNotFound(name));
        }

        if (IsImported(name)
            && (policy.DnsMode != DeriveDnsMode(name) || policy.SearchDomains.Count > 0))
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ProfileImportedImmutable,
                $"'{name}' was imported, so its DNS mode follows the configuration; fix the file and import it again."));
        }

        if (_stateStore is null)
        {
            return Result<TunnelPolicy>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.StateUnavailable,
                "The application has no state store, so the policy cannot be remembered."));
        }

        var loaded = _stateStore.Load();
        if (!loaded.TryGetValue(out var state))
        {
            return Result<TunnelPolicy>.Failure(loaded.Error);
        }

        var existing = state.Tunnels.FirstOrDefault(entry =>
            entry.Scope == _scope &&
            string.Equals(entry.Name, name, StringComparison.Ordinal));

        var updated = (existing ?? new TunnelStateEntry
        {
            Name = name,
            Scope = _scope,
            Source = "unknown",
        }) with
        {
            AutoReconnect = policy.AutoReconnect,
            DnsMode = policy.DnsMode,
            DnsSearchDomains = policy.SearchDomains.ToArray(),
            UpdatedAt = DateTimeOffset.UtcNow,
            Verified = false,
        };

        var tunnels = state.Tunnels
            .Where(other => !(other.Scope == _scope && string.Equals(other.Name, name, StringComparison.Ordinal)))
            .Append(updated)
            .OrderBy(other => other.Name, StringComparer.Ordinal)
            .ToArray();

        var saved = _stateStore.Save(state with { Tunnels = tunnels });
        if (!saved.IsSuccess)
        {
            return Result<TunnelPolicy>.Failure(saved.Error);
        }

        var read = _store.Read(name);
        if (connection is not null && read.TryGetValue(out var text))
        {
            var parsed = WireGuardConfigParser.Parse(name, text);
            if (parsed.TryGetValue(out var configuration))
            {
                var applied = await ApplyPolicyAsync(name, connection.Name, configuration, reapplyWhenActive: true, cancellationToken).ConfigureAwait(false);
                if (!applied.IsSuccess)
                {
                    return Result<TunnelPolicy>.Failure(applied.Error);
                }
            }
        }

        return Result<TunnelPolicy>.Success(policy);
    }

    private async Task<Result<string>> ApplyPolicyAsync(
        string name,
        string connectionId,
        TunnelConfiguration configuration,
        bool reapplyWhenActive,
        CancellationToken cancellationToken)
    {
        if (_networkManager is null)
        {
            return Result<string>.Success(name);
        }

        var policy = GetPolicy(name);
        var includeIpv6 = configuration.Interface.Addresses
            .Select(address => address.Split('/', 2)[0])
            .Any(address => IPAddress.TryParse(address, out var parsed) &&
                parsed.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6);

        var applied = await _networkManager
            .ApplyDnsAsync(
                connectionId,
                configuration.Interface.Dns,
                policy.SearchDomains,
                policy.DnsMode,
                includeIpv6,
                cancellationToken)
            .ConfigureAwait(false);
        if (!applied.IsSuccess)
        {
            return applied;
        }

        var auto = await _networkManager
            .SetAutoConnectAsync(connectionId, policy.AutoReconnect, priority: 0, cancellationToken)
            .ConfigureAwait(false);
        if (!auto.IsSuccess)
        {
            return auto;
        }

        if (!reapplyWhenActive)
        {
            return applied;
        }

        var connection = await FindNetworkManagerConnectionAsync(connectionId, cancellationToken).ConfigureAwait(false);
        return connection is { IsActive: true }
            ? await _networkManager.ReapplyAsync(connection.InterfaceName, cancellationToken).ConfigureAwait(false)
            : applied;
    }

    public Task<Result<DnsState>> DescribeDnsAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _dnsStateReader is null
            ? Task.FromResult(Result<DnsState>.Failure(WireGuardErrors.DnsUnavailable()))
            : _dnsStateReader.ReadAsync(ResolveInterfaceName(name), cancellationToken);
    }

    public Result<Ipv6Description> DescribeIpv6(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var read = _store.Read(name);
        if (!read.TryGetValue(out var text))
        {
            return Result<Ipv6Description>.Failure(read.Error);
        }

        var parsed = WireGuardConfigParser.Parse(name, text);
        if (!parsed.TryGetValue(out var configuration))
        {
            return Result<Ipv6Description>.Failure(parsed.Error);
        }

        var hostHasIpv6 = _fileSystem is not null && Ipv6Host.HasGlobalAddress(_fileSystem);
        return Result<Ipv6Description>.Success(new Ipv6Description(Ipv6Profile.Classify(configuration), hostHasIpv6));
    }

    private async Task<Result<string>> EnsureNetworkManagerAsync(string name, CancellationToken cancellationToken)
    {
        if (_networkManagerOwner is null)
        {
            return Result<string>.Success(name);
        }

        var exists = _store.Exists(name);
        if (!exists.TryGetValue(out var hasFile) || !hasFile)
        {
            return Result<string>.Success(name);
        }

        var read = _store.Read(name);
        if (!read.TryGetValue(out var text))
        {
            return Result<string>.Failure(read.Error);
        }

        var parsed = WireGuardConfigParser.Parse(name, text);
        if (!parsed.TryGetValue(out var configuration))
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ConfigParseError,
                parsed.Error.Message));
        }

        var validated = TunnelValidator.Validate(configuration);
        if (!validated.TryGetValue(out var validConfiguration))
        {
            return Result<string>.Failure(validated.Error);
        }

        var importConfiguration = validConfiguration with
        {
            Interface = validConfiguration.Interface with
            {
                PreUp = [],
                PostUp = [],
                PreDown = [],
                PostDown = [],
            },
        };

        Directory.CreateDirectory(_importDirectory);
        var directory = Path.Combine(_importDirectory, string.Concat("import-", Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(
            directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temp = Path.Combine(directory, string.Concat(name, ".conf"));
        var written = _store.WriteFile(temp, PrepareImportText(importConfiguration));
        if (!written.TryGetValue(out _))
        {
            return Result<string>.Failure(written.Error);
        }

        try
        {
            var connectionId = EffectiveId(name);
            var ensured = await _networkManager!.EnsureAsync(connectionId, name, temp, _networkManagerOwner, cancellationToken).ConfigureAwait(false);
            return ensured.IsSuccess
                ? await ApplyPolicyAsync(name, connectionId, validConfiguration, reapplyWhenActive: false, cancellationToken).ConfigureAwait(false)
                : Result<string>.Failure(ensured.Error);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private string PrepareImportText(TunnelConfiguration configuration)
    {
        var completeness = Ipv6Profile.Classify(configuration);
        if (completeness == Ipv6Completeness.None)
        {
            return WireGuardConfigWriter.Write(configuration);
        }

        if (completeness == Ipv6Completeness.Complete && _fileSystem is not null && Ipv6Host.HasGlobalAddress(_fileSystem))
        {
            return WireGuardConfigWriter.Write(configuration);
        }

        return WireGuardConfigWriter.Write(Ipv6Profile.StripIpv6(configuration));
    }

    public Result<string> Import(string name, string sourcePath)
    {
        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(Import)));
        }

        if (!TunnelNameRules.IsValid(name))
        {
            return Result<string>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.TunnelNameInvalid,
                $"'{name}' is not a usable tunnel name."));
        }

        var read = _store.ReadFile(sourcePath);
        if (!read.TryGetValue(out var text))
        {
            return Result<string>.Failure(read.Error);
        }

        var parsed = WireGuardConfigParser.Parse(name, text);
        if (!parsed.TryGetValue(out var configuration))
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ImportInvalid,
                parsed.Error.Message));
        }

        var validated = TunnelValidator.Validate(configuration);
        if (!validated.TryGetValue(out var value))
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ImportInvalid,
                validated.Error.Message));
        }

        if (KnownTunnels().ContainsKey(name))
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.TunnelNameConflict,
                $"A configuration for '{name}' already exists; choose another name or edit it instead."));
        }

        var exists = _store.Exists(name);
        if (exists.TryGetValue(out var alreadyExists) && alreadyExists)
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.TunnelNameConflict,
                $"A configuration for '{name}' already exists; choose another name or edit it instead."));
        }

        var collision = FindAddressCollision(value);
        if (collision is not null)
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ConfigExists,
                $"'{name}' uses {collision.Value.Address}, already used by '{collision.Value.Name}'; only one profile per tunnel address can be up."));
        }

        var written = _store.Write(value.Name, WireGuardConfigWriter.Write(value));
        if (written.IsSuccess)
        {
            Remember(value, "imported");
        }

        return written;
    }

    private static string AddressPart(string address) => address.Split('/', 2)[0];

    private (string Address, string Name)? FindAddressCollision(TunnelConfiguration candidate)
    {
        var configured = _store.ListTunnelNames();
        if (!configured.TryGetValue(out var names))
        {
            return null;
        }

        var wanted = candidate.Interface.Addresses.Select(AddressPart).ToHashSet(StringComparer.Ordinal);
        foreach (var other in names)
        {
            if (string.Equals(other, candidate.Name, StringComparison.Ordinal))
            {
                continue;
            }

            var read = _store.Read(other);
            if (!read.TryGetValue(out var text)
                || !WireGuardConfigParser.Parse(other, text).TryGetValue(out var configuration))
            {
                continue;
            }

            foreach (var address in configuration.Interface.Addresses)
            {
                if (wanted.Contains(AddressPart(address)))
                {
                    return (address, other);
                }
            }
        }

        return null;
    }

    public Result<string> RemoveSourceFile(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        if (_readOnly)
        {
            return Result<string>.Failure(WireGuardErrors.ReadOnly(nameof(RemoveSourceFile)));
        }

        var exists = _store.FileExists(sourcePath);
        if (!exists.TryGetValue(out var present))
        {
            return Result<string>.Failure(exists.Error);
        }

        return present
            ? _store.RemoveFile(sourcePath)
            : Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ConfigNotFound,
                "The imported file is no longer there."));
    }

    public Result<string> Export(string name, string destinationPath)
    {
        var read = _store.Read(name);
        if (!read.TryGetValue(out var text))
        {
            return Result<string>.Failure(read.Error);
        }

        var existing = _store.FileExists(destinationPath);
        if (existing.TryGetValue(out var exists) && exists)
        {
            return Result<string>.Failure(WireGuardErrors.Configuration(
                WireGuardErrorCodes.ExportFailed,
                $"'{destinationPath}' already exists; choose a different file."));
        }

        var write = _store.WriteFile(destinationPath, text);
        return write.IsSuccess
            ? write
            : Result<string>.Failure(WireGuardErrors.Configuration(WireGuardErrorCodes.ExportFailed, write.Error.Message));
    }

    public Task<Result<SecretKey>> GeneratePrivateKeyAsync(CancellationToken cancellationToken = default) =>
        _runtime.GeneratePrivateKeyAsync(cancellationToken);

    public Task<Result<SecretKey>> GeneratePresharedKeyAsync(CancellationToken cancellationToken = default) =>
        _runtime.GeneratePresharedKeyAsync(cancellationToken);

    public Task<Result<string>> DerivePublicKeyAsync(SecretKey privateKey, CancellationToken cancellationToken = default) =>
        _runtime.DerivePublicKeyAsync(privateKey, cancellationToken);
}
