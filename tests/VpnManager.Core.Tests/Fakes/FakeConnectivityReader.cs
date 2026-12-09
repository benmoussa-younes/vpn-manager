using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeConnectivityReader : IConnectivityReader
{
    internal NetworkConnectivity Connectivity { get; set; } = NetworkConnectivity.Full;

    public Task<NetworkConnectivity> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Connectivity);
}
