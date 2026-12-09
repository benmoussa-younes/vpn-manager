namespace VpnManager.Core.Model;

public sealed record TunnelSummary(
    string Name,
    TunnelState State,
    bool HasConfiguration,
    int PeerCount,
    int? ListenPort,
    string? Note = null,
    TunnelSource Source = TunnelSource.Configuration,
    string? DisplayName = null);
