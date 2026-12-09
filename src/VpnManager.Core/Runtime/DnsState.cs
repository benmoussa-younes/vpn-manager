namespace VpnManager.Core.Runtime;

public sealed record DnsState(IReadOnlyList<string> Servers, IReadOnlyList<string> Domains, bool DefaultRoute);
