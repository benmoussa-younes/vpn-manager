namespace VpnManager.Core.Model;

public sealed record PeerConfiguration
{
    public string PublicKey { get; init; } = string.Empty;

    public SecretKey? PresharedKey { get; init; }

    public IReadOnlyList<string> AllowedIPs { get; init; } = [];

    public string? Endpoint { get; init; }

    public int? PersistentKeepalive { get; init; }

    public string? Label { get; init; }
}
