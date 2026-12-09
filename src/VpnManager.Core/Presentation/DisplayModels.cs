namespace VpnManager.Core.Presentation;

using VpnManager.Core.Model;

public sealed record TunnelListItem(
    string Name,
    string State,
    string Peers,
    string Configuration,
    string? Note,
    TunnelSource Source = TunnelSource.Configuration,
    string? DisplayName = null)
{
    public string ShownName => string.IsNullOrEmpty(DisplayName) ? Name : DisplayName;
}

public sealed record TunnelRenameSnapshot(string Name, string CurrentDisplayName);

public sealed record TunnelRenameInput(string Name, string DisplayName);

public sealed record TransferView(
    string DownloadRate,
    string DownloadTotal,
    string UploadRate,
    string UploadTotal,
    long DownloadBytesPerSecond = 0,
    long UploadBytesPerSecond = 0);
