using VpnManager.Core.Model;

namespace VpnManager.Core.State;

public sealed record ApplicationState
{
    public const int CurrentVersion = 2;

    private Dictionary<string, string> _displayNames = new(StringComparer.Ordinal);

    public int Version { get; init; } = CurrentVersion;

    public TunnelScope? LastScope { get; init; }

    public IReadOnlyList<TunnelStateEntry> Tunnels { get; init; } = [];

    public Dictionary<string, string> DisplayNames
    {
        get => _displayNames;
        init => _displayNames = value ?? new(StringComparer.Ordinal);
    }
}
