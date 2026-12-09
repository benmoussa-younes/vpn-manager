namespace VpnManager.Core.Model;

public sealed record WireGuardInterface
{
    public string Name { get; init; } = string.Empty;

    public string? PublicKey { get; init; }

    public int? ListenPort { get; init; }

    public string? FwMark { get; init; }

    public IReadOnlyList<WireGuardPeer> Peers { get; init; } = [];
}
