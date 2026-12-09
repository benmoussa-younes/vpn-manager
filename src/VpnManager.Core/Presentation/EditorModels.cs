using VpnManager.Core.Model;

namespace VpnManager.Core.Presentation;

public sealed record EditorPeerInput(
    string Label,
    string PublicKey,
    string PresharedKey,
    string AllowedIps,
    string Endpoint,
    string PersistentKeepalive);

public sealed record EditorSnapshot(
    string Title,
    bool IsNew,
    string Name,
    bool NameEditable,
    string Addresses,
    string Dns,
    string ListenPort,
    string Mtu,
    string Table,
    TunnelRoutingMode RoutingMode,
    bool HasPrivateKey,
    string? PublicKey,
    IReadOnlyList<EditorPeerInput> Peers)
{
    public bool IsReadOnly { get; init; }
}

public sealed record EditorInput(
    string Name,
    string PrivateKey,
    string Addresses,
    string Dns,
    string ListenPort,
    string Mtu,
    string Table,
    TunnelRoutingMode RoutingMode,
    IReadOnlyList<EditorPeerInput> Peers);

public static class EditorField
{
    public const string General = "editor.general";

    public const string Name = "editor.name";

    public const string PrivateKey = "editor.privateKey";

    public const string Addresses = "editor.addresses";

    public const string Dns = "editor.dns";

    public const string ListenPort = "editor.listenPort";

    public const string Mtu = "editor.mtu";

    public const string Table = "editor.table";

    public const string RoutingMode = "editor.routingMode";

    public const string PeerPublicKey = "editor.peer.publicKey";

    public const string PeerPresharedKey = "editor.peer.presharedKey";

    public const string PeerAllowedIps = "editor.peer.allowedIps";

    public const string PeerEndpoint = "editor.peer.endpoint";

    public const string PeerKeepalive = "editor.peer.keepalive";

    public static string FromErrorCode(string errorCode) => errorCode switch
    {
        Model.WireGuardErrorCodes.TunnelNameEmpty => Name,
        Model.WireGuardErrorCodes.TunnelNameInvalid => Name,
        Model.WireGuardErrorCodes.PrivateKeyMissing => PrivateKey,
        Model.WireGuardErrorCodes.PrivateKeyInvalid => PrivateKey,
        Model.WireGuardErrorCodes.AddressMissing => Addresses,
        Model.WireGuardErrorCodes.AddressInvalid => Addresses,
        Model.WireGuardErrorCodes.DnsInvalid => Dns,
        Model.WireGuardErrorCodes.ListenPortInvalid => ListenPort,
        Model.WireGuardErrorCodes.MtuInvalid => Mtu,
        Model.WireGuardErrorCodes.TableInvalid => Table,
        Model.WireGuardErrorCodes.FwMarkInvalid => Table,
        Model.WireGuardErrorCodes.RoutingModeSplitMissingAllowedIps => PeerAllowedIps,
        Model.WireGuardErrorCodes.PeerPublicKeyMissing => PeerPublicKey,
        Model.WireGuardErrorCodes.PeerPublicKeyDuplicate => PeerPublicKey,
        Model.WireGuardErrorCodes.KeyInvalid => PeerPublicKey,
        Model.WireGuardErrorCodes.PresharedKeyInvalid => PeerPresharedKey,
        Model.WireGuardErrorCodes.PeerAllowedIpsMissing => PeerAllowedIps,
        Model.WireGuardErrorCodes.AllowedIpsInvalid => PeerAllowedIps,
        Model.WireGuardErrorCodes.EndpointInvalid => PeerEndpoint,
        Model.WireGuardErrorCodes.KeepaliveInvalid => PeerKeepalive,
        _ => General,
    };
}
