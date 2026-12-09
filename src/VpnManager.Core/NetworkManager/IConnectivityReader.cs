namespace VpnManager.Core.NetworkManager;

public enum NetworkConnectivity
{
    Unknown = 0,

    None = 1,

    Limited = 2,

    Portal = 3,

    Full = 4,
}

public interface IConnectivityReader
{
    Task<NetworkConnectivity> ReadAsync(CancellationToken cancellationToken = default);
}
