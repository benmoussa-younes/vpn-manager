using Core.Results;

namespace VpnManager.Core.Model;

public static class WireGuardErrors
{
    public static CoreError Validation(string code, string message) => new(code, message);

    public static CoreError Configuration(string code, string message) => new(code, message);

    public static CoreError ConfigNotFound(string name) => new(
        WireGuardErrorCodes.ConfigNotFound,
        $"No configuration file exists for tunnel '{name}'.");

    public static CoreError ConfigExists(string name) => new(
        WireGuardErrorCodes.ConfigExists,
        $"A configuration file already exists for tunnel '{name}'.");

    public static CoreError PermissionDenied(string path, string message) => new(
        WireGuardErrorCodes.ConfigPermissionDenied,
        $"Permission denied for '{path}'. The account does not have read or write access to it. ({message})");

    public static CoreError CommandFailed(string command, int exitCode, string standardError)
    {
        var detail = string.IsNullOrWhiteSpace(standardError) ? "no standard error was produced" : standardError.Trim();
        return new CoreError(
            WireGuardErrorCodes.CommandFailed,
            $"'{command}' exited with code {exitCode}: {detail}");
    }

    public static CoreError CommandPermissionDenied(string command, string standardError)
    {
        var detail = string.IsNullOrWhiteSpace(standardError) ? "the operating system refused the operation" : standardError.Trim();
        return new CoreError(
            WireGuardErrorCodes.PermissionDenied,
            $"'{command}' needs privileges this process does not have: {detail}");
    }

    public static CoreError ToolsUnavailable(string executable) => new(
        WireGuardErrorCodes.ToolsUnavailable,
        $"The '{executable}' executable could not be started. Install the package that provides it.");

    public static CoreError InterfaceNotFound(string name) => new(
        WireGuardErrorCodes.InterfaceNotFound,
        $"Interface '{name}' does not exist.");

    public static CoreError KeyGenerationFailed(string message) => new(
        WireGuardErrorCodes.KeyGenerationFailed,
        $"Key generation failed: {message}");

    public static CoreError NetworkManagerUnavailable() => new(
        WireGuardErrorCodes.NetworkManagerUnavailable,
        "NetworkManager is not available on this machine; its WireGuard connections cannot be read or changed.");

    public static CoreError NetworkManagerFailed(string command, int exitCode, string standardError)
    {
        var detail = string.IsNullOrWhiteSpace(standardError) ? "no standard error was produced" : standardError.Trim();
        return new CoreError(
            WireGuardErrorCodes.NetworkManagerFailed,
            $"'{command}' exited with code {exitCode}: {detail}");
    }

    public static CoreError NetworkManagerStateUnchanged(string name, bool activate) => new(
        WireGuardErrorCodes.NetworkManagerFailed,
        activate
            ? $"NetworkManager did not bring the connection '{name}' up; it is still inactive."
            : $"NetworkManager did not take the connection '{name}' down; it is still active.");

    public static CoreError NetworkManagerUnauthorized() => new(
        WireGuardErrorCodes.NetworkManagerFailed,
        "NetworkManager refused the change because this session is not authorized. Run the command from the active desktop session so the polkit rule can authorize the user.");

    public static CoreError NetworkManagerInvalidConnection(string name) => new(
        WireGuardErrorCodes.NetworkManagerInvalidConnection,
        $"NetworkManager connection '{name}' is not a safe command argument.");

    public static CoreError NetworkManagerInvalidPath(string path) => new(
        WireGuardErrorCodes.NetworkManagerInvalidPath,
        $"The path '{path}' cannot be handed to NetworkManager: it starts with '-', which would be read as an option.");

    public static CoreError NetworkManagerInvalidPriority(int priority) => new(
        WireGuardErrorCodes.NetworkManagerInvalidPriority,
        $"NetworkManager autoconnect priority {priority} is outside -999 to 999.");

    public static CoreError NetworkManagerManaged(string name) => new(
        WireGuardErrorCodes.NetworkManagerManaged,
        $"Tunnel '{name}' is a NetworkManager connection; it is provisioned with the workstation and is not a wg-quick file.");

    public static CoreError ReadOnly() => new(
        WireGuardErrorCodes.ReadOnly,
        "The session is read-only; this change is not allowed.");

    public static CoreError TunnelAlreadyConnected(string active, string requested) => new(
        WireGuardErrorCodes.TunnelAlreadyConnected,
        $"Tunnel '{active}' is already connected. Disconnect it before connecting '{requested}'; only one tunnel can be connected at a time.");

    public static CoreError StateUnavailable() => new(
        WireGuardErrorCodes.StateUnavailable,
        "The application has no state store, so the change cannot be remembered.");

    public static CoreError DnsUnavailable() => new(
        WireGuardErrorCodes.DnsUnavailable,
        "The resolver state is not available on this machine.");
}
