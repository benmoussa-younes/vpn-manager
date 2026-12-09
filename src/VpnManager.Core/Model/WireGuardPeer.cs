using Core.Primitives;

namespace VpnManager.Core.Model;

public sealed record WireGuardPeer
{
    public string PublicKey { get; init; } = string.Empty;

    public bool HasPresharedKey { get; init; }

    public string? Endpoint { get; init; }

    public IReadOnlyList<string> AllowedIPs { get; init; } = [];

    public TimeSpan? LatestHandshakeAge { get; init; }

    public string? LatestHandshakeText { get; init; }

    public ByteSize Received { get; init; }

    public ByteSize Sent { get; init; }

    public int? PersistentKeepalive { get; init; }
}
