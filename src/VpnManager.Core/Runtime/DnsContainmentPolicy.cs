namespace VpnManager.Core.Runtime;

public static class DnsContainmentPolicy
{
    public static DnsContainment Classify(DnsState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.DefaultRoute || state.Domains.Any(domain => domain is "~." or "."))
        {
            return DnsContainment.Contained;
        }

        return state.Domains.Count > 0 ? DnsContainment.Split : DnsContainment.Uncontained;
    }

    public static string Describe(DnsContainment containment) => containment switch
    {
        DnsContainment.Contained => "every name resolves through the tunnel",
        DnsContainment.Split => "only the tunnel's domains resolve through it",
        DnsContainment.Uncontained => "no routing domain; the physical resolver may still answer",
        _ => "unknown",
    };
}
