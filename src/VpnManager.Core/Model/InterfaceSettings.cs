namespace VpnManager.Core.Model;

public sealed record InterfaceSettings
{
    public SecretKey PrivateKey { get; init; } = SecretKey.Empty;

    public IReadOnlyList<string> Addresses { get; init; } = [];

    public IReadOnlyList<string> Dns { get; init; } = [];

    public int? ListenPort { get; init; }

    public int? Mtu { get; init; }

    public string? Table { get; init; }

    public string? FwMark { get; init; }

    public bool? SaveConfig { get; init; }

    public IReadOnlyList<string> PreUp { get; init; } = [];

    public IReadOnlyList<string> PostUp { get; init; } = [];

    public IReadOnlyList<string> PreDown { get; init; } = [];

    public IReadOnlyList<string> PostDown { get; init; } = [];
}
