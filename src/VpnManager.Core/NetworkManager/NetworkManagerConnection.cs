namespace VpnManager.Core.NetworkManager;

public sealed record NetworkManagerConnection(
    string Name,
    string InterfaceName,
    bool IsActive,
    IReadOnlyList<string> Permissions)
{
    public bool IsOwnedBy(string? userName) =>
        !string.IsNullOrWhiteSpace(userName)
        && Permissions.Contains(string.Concat("user:", userName), StringComparer.Ordinal);
}
