namespace VpnManager.Core.Model;

public sealed record TunnelConfiguration
{
    public string Name { get; init; } = string.Empty;

    public InterfaceSettings Interface { get; init; } = new();

    public IReadOnlyList<PeerConfiguration> Peers { get; init; } = [];
}
