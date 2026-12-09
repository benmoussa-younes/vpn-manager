using System.Text.Json.Serialization;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.State;

public sealed record TunnelStateEntry
{
    public string Name { get; init; } = string.Empty;

    public TunnelScope Scope { get; init; }

    public string Source { get; init; } = "unknown";

    public int PeerCount { get; init; }

    public int? ListenPort { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    public bool Verified { get; init; }

    private readonly NetworkManagerDnsMode _dnsMode = NetworkManagerDnsMode.Profile;

    public bool AutoReconnect { get; init; } = true;

    [JsonConverter(typeof(NetworkManagerDnsModeJsonConverter))]
    public NetworkManagerDnsMode DnsMode
    {
        get => _dnsMode;
        init => _dnsMode = Enum.IsDefined(value) ? value : NetworkManagerDnsMode.Profile;
    }

    public IReadOnlyList<string> DnsSearchDomains { get; init; } = [];
}
