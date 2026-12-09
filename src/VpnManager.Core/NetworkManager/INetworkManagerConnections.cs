using Core.Results;

namespace VpnManager.Core.NetworkManager;

public interface INetworkManagerConnections
{
    Task<Result<IReadOnlyList<NetworkManagerConnection>>> ListWireGuardConnectionsAsync(CancellationToken cancellationToken = default);

    Task<Result<string>> EnsureAsync(
        string connectionName,
        string interfaceName,
        string configPath,
        string owner,
        CancellationToken cancellationToken = default);

    Task<Result<string>> SetAutoConnectAsync(
        string connectionName,
        bool autoConnect,
        int priority,
        CancellationToken cancellationToken = default);

    Task<Result<string>> ApplyDnsAsync(
        string connectionName,
        IReadOnlyList<string> dnsEntries,
        IReadOnlyList<string> searchDomains,
        NetworkManagerDnsMode mode,
        bool includeIpv6 = true,
        CancellationToken cancellationToken = default);

    Task<Result<string>> SetConnectionIdAsync(
        string connectionName,
        string newConnectionName,
        CancellationToken cancellationToken = default);

    Task<Result<string>> ReapplyAsync(string deviceName, CancellationToken cancellationToken = default);

    Task<Result<string>> ActivateAsync(string connectionName, CancellationToken cancellationToken = default);

    Task<Result<string>> DeactivateAsync(string connectionName, CancellationToken cancellationToken = default);

    Task<Result<string>> DeleteAsync(string connectionName, CancellationToken cancellationToken = default);
}
