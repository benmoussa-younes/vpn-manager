using Core.Results;
using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeNetworkManagerConnections : INetworkManagerConnections
{
    internal List<NetworkManagerConnection> Connections { get; } = [];

    internal List<(string Old, string New)> IdChanges { get; } = [];

    internal List<string> Reapplied { get; } = [];

    internal List<string> Activated { get; } = [];

    internal List<string> Deactivated { get; } = [];

    internal List<string> Ensured { get; } = [];

    internal List<string> Deleted { get; } = [];

    internal List<(string Name, bool AutoConnect, int Priority)> AutoConnectChanges { get; } = [];

    internal List<(string Name, IReadOnlyList<string> Dns, IReadOnlyList<string> Search, NetworkManagerDnsMode Mode, bool IncludeIpv6)> DnsChanges { get; } = [];

    internal List<string> Calls { get; } = [];

    internal CoreError? PolicyError { get; set; }

    internal CoreError? ListError { get; set; }

    internal CoreError? ChangeError { get; set; }

    internal CoreError? IdChangeError { get; set; }

    internal CoreError? EnsureError { get; set; }

    public Task<Result<IReadOnlyList<NetworkManagerConnection>>> ListWireGuardConnectionsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(ListError is null
            ? Result<IReadOnlyList<NetworkManagerConnection>>.Success(Connections.ToArray())
            : Result<IReadOnlyList<NetworkManagerConnection>>.Failure(ListError));

    public Task<Result<string>> EnsureAsync(
        string connectionName,
        string interfaceName,
        string configPath,
        string owner,
        CancellationToken cancellationToken = default)
    {
        Ensured.Add(connectionName);
        return Task.FromResult(EnsureError is null
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(EnsureError));
    }

    public Task<Result<string>> SetAutoConnectAsync(
        string connectionName,
        bool autoConnect,
        int priority,
        CancellationToken cancellationToken = default)
    {
        AutoConnectChanges.Add((connectionName, autoConnect, priority));
        Calls.Add($"autoconnect:{connectionName}");
        return Task.FromResult(PolicyError is null
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(PolicyError));
    }

    public Task<Result<string>> ApplyDnsAsync(
        string connectionName,
        IReadOnlyList<string> dnsEntries,
        IReadOnlyList<string> searchDomains,
        NetworkManagerDnsMode mode,
        bool includeIpv6 = true,
        CancellationToken cancellationToken = default)
    {
        DnsChanges.Add((connectionName, dnsEntries, searchDomains, mode, includeIpv6));
        Calls.Add($"dns:{connectionName}");
        return Task.FromResult(PolicyError is null
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(PolicyError));
    }

    public Task<Result<string>> SetConnectionIdAsync(
        string connectionName,
        string newConnectionName,
        CancellationToken cancellationToken = default)
    {
        if (IdChangeError is not null)
        {
            return Task.FromResult(Result<string>.Failure(IdChangeError));
        }

        IdChanges.Add((connectionName, newConnectionName));
        return Task.FromResult(Result<string>.Success(newConnectionName));
    }

    public Task<Result<string>> ReapplyAsync(string deviceName, CancellationToken cancellationToken = default)
    {
        Reapplied.Add(deviceName);
        return Task.FromResult(Result<string>.Success(deviceName));
    }

    public Task<Result<string>> ActivateAsync(string connectionName, CancellationToken cancellationToken = default)
    {
        Activated.Add(connectionName);
        return Task.FromResult(ChangeError is null
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(ChangeError));
    }

    public Task<Result<string>> DeactivateAsync(string connectionName, CancellationToken cancellationToken = default)
    {
        Deactivated.Add(connectionName);
        return Task.FromResult(ChangeError is null
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(ChangeError));
    }

    public Task<Result<string>> DeleteAsync(string connectionName, CancellationToken cancellationToken = default)
    {
        Deleted.Add(connectionName);
        return Task.FromResult(ChangeError is null
            ? Result<string>.Success(connectionName)
            : Result<string>.Failure(ChangeError));
    }
}
