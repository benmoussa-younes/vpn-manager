namespace VpnManager.Core.Runtime;

public static class ResolvectlOutputParser
{
    private const string ServersPrefix = "DNS Servers:";
    private const string DomainPrefix = "DNS Domain:";
    private const string DefaultRoutePrefix = "Default Route:";

    public static bool TryParse(string? text, out DnsState state)
    {
        state = null!;

        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var servers = new List<string>();
        var domains = new List<string>();
        var defaultRoute = false;
        var found = false;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();

            if (line.StartsWith(ServersPrefix, StringComparison.Ordinal))
            {
                servers.AddRange(Split(line[ServersPrefix.Length..]));
                found = true;
            }
            else if (line.StartsWith(DomainPrefix, StringComparison.Ordinal))
            {
                domains.AddRange(Split(line[DomainPrefix.Length..]));
                found = true;
            }
            else if (line.StartsWith(DefaultRoutePrefix, StringComparison.Ordinal))
            {
                defaultRoute = line[DefaultRoutePrefix.Length..].Trim().Equals("yes", StringComparison.OrdinalIgnoreCase);
                found = true;
            }
        }

        state = new DnsState(servers, domains, defaultRoute);
        return found;
    }

    private static string[] Split(string value) =>
        value.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
