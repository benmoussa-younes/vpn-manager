namespace VpnManager.Core.Model;

public static class WireGuardErrorCodes
{
    public const string TunnelNameEmpty = "validation.tunnel_name.empty";

    public const string TunnelNameInvalid = "validation.tunnel_name.invalid";

    public const string DisplayNameInvalid = "validation.display_name.invalid";

    public const string PrivateKeyMissing = "validation.private_key.missing";

    public const string PrivateKeyInvalid = "validation.private_key.invalid";

    public const string KeyInvalid = "validation.key.invalid";

    public const string PresharedKeyInvalid = "validation.preshared_key.invalid";

    public const string AddressMissing = "validation.address.missing";

    public const string AddressInvalid = "validation.address.invalid";

    public const string ListenPortInvalid = "validation.listen_port.invalid";

    public const string MtuInvalid = "validation.mtu.invalid";

    public const string DnsInvalid = "validation.dns.invalid";

    public const string TableInvalid = "validation.table.invalid";

    public const string FwMarkInvalid = "validation.fwmark.invalid";

    public const string RoutingModeSplitMissingAllowedIps = "validation.routing_mode.split_missing_allowed_ips";

    public const string PeerPublicKeyMissing = "validation.peer.public_key.missing";

    public const string PeerPublicKeyDuplicate = "validation.peer.public_key.duplicate";

    public const string PeerAllowedIpsMissing = "validation.peer.allowed_ips.missing";

    public const string AllowedIpsInvalid = "validation.allowed_ips.invalid";

    public const string EndpointInvalid = "validation.endpoint.invalid";

    public const string KeepaliveInvalid = "validation.keepalive.invalid";

    public const string ConfigNotFound = "config.not_found";

    public const string ConfigExists = "config.exists";

    public const string ConfigParseError = "config.parse_error";

    public const string ConfigUnsupportedKey = "config.unsupported_key";

    public const string ConfigReadFailed = "config.read_failed";

    public const string ConfigWriteFailed = "config.write_failed";

    public const string ConfigDeleteFailed = "config.delete_failed";

    public const string ConfigListFailed = "config.list_failed";

    public const string ConfigPermissionDenied = "config.permission_denied";

    public const string CountersUnavailable = "runtime.counters_unavailable";

    public const string DnsUnavailable = "runtime.dns_unavailable";

    public const string ToolsUnavailable = "runtime.tools_unavailable";

    public const string CommandFailed = "runtime.command_failed";

    public const string PermissionDenied = "runtime.permission_denied";

    public const string InterfaceNotFound = "runtime.interface_not_found";

    public const string ParseError = "runtime.parse_error";

    public const string KeyGenerationFailed = "runtime.key_generation_failed";

    public const string TunnelAlreadyUp = "tunnel.already_up";

    public const string TunnelAlreadyConnected = "tunnel.already_connected";

    public const string TunnelNotUp = "tunnel.not_up";

    public const string TunnelNameConflict = "tunnel.name_conflict";

    public const string ImportInvalid = "import.invalid";

    public const string ExportFailed = "export.failed";

    public const string NetworkManagerUnavailable = "network_manager.unavailable";

    public const string NetworkManagerFailed = "network_manager.failed";

    public const string NetworkManagerInvalidConnection = "network_manager.invalid_connection";

    public const string NetworkManagerInvalidPath = "network_manager.invalid_path";

    public const string NetworkManagerInvalidPriority = "network_manager.invalid_priority";

    public const string NetworkManagerManaged = "network_manager.managed";

    public const string ReadOnly = "read_only.refused";

    public const string ProfileImportedImmutable = "profile.imported.immutable";

    public const string StateUnavailable = "state.unavailable";
}
