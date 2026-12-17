using System.Globalization;
using VpnManager.App.Privileges;
using VpnManager.Core.Model;
using VpnManager.Core.Process;
using VpnManager.Core.Runtime;

namespace VpnManager.App.Diagnostics;

public static class DiagnosticsCommand
{
    public const string Flag = "--diagnostics";

    public static bool IsRequested(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.Contains(Flag, StringComparer.Ordinal);
    }

    public static async Task<int> RunAsync(TextWriter output, CompositionRoot root)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(root);

        output.WriteLine("VPN Manager - diagnostics");
        output.WriteLine($"configuration directory: {root.Store.ConfigDirectory}");
        output.WriteLine(string.Concat("executables: ", await DescribeExecutablesAsync(root.ProcessRunner).ConfigureAwait(false)));

        var prerequisite = root.RoutingPrerequisite.Read();
        output.WriteLine(prerequisite is null
            ? "full-tunnel prerequisite: unknown"
            : prerequisite.IsSatisfied
                ? "full-tunnel prerequisite: satisfied"
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"full-tunnel prerequisite: MISSING (src_valid_mark={prerequisite.SrcValidMark}, rp_filter={prerequisite.RpFilter}) - {prerequisite.Remediation}"));

        var names = await root.Runtime.ListInterfaceNamesAsync().ConfigureAwait(false);
        output.WriteLine(names.TryGetValue(out var interfaces)
            ? string.Create(CultureInfo.InvariantCulture, $"kernel interfaces: {(interfaces.Count == 0 ? "(none)" : string.Join(' ', interfaces))}")
            : $"kernel interfaces: unavailable ({names.Error.Message})");

        if (names.TryGetValue(out var interfaceNames))
        {
            foreach (var name in interfaceNames)
            {
                var counters = root.CounterReader.Read(name);
                output.WriteLine(counters.TryGetValue(out var sample)
                    ? string.Create(CultureInfo.InvariantCulture, $"counters {name}: {sample.ReceivedBytes} B received, {sample.SentBytes} B sent")
                    : $"counters {name}: unavailable ({counters.Error.Message})");
            }
        }

        var tunnels = await root.Service.ListTunnelsAsync().ConfigureAwait(false);
        if (tunnels.TryGetValue(out var rows))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"tunnels: {rows.Count}"));
            foreach (var row in rows)
            {
                output.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {row.Name}: state={row.State} configured={row.HasConfiguration} peers={row.PeerCount}"));

                if (row.Note is not null)
                {
                    output.WriteLine($"    note: {row.Note}");
                }

                if (row.Source == TunnelSource.Configuration)
                {
                    var ipv6 = root.Service.DescribeIpv6(row.Name);
                    output.WriteLine(ipv6.TryGetValue(out var description)
                        ? string.Create(CultureInfo.InvariantCulture, $"    ipv6: {description.Profile} (host IPv6: {(description.HostHasIpv6 ? "yes" : "no")})")
                        : $"    ipv6: unknown ({ipv6.Error.Message})");
                }

                if (row.State == TunnelState.Up)
                {
                    var dns = await root.Service.DescribeDnsAsync(row.Name).ConfigureAwait(false);
                    if (dns.TryGetValue(out var dnsState))
                    {
                        var containment = DnsContainmentPolicy.Classify(dnsState);
                        output.WriteLine(string.Create(
                            CultureInfo.InvariantCulture,
                            $"    dns: {containment} - {DnsContainmentPolicy.Describe(containment)}"));
                    }
                    else
                    {
                        output.WriteLine($"    dns: unknown ({dns.Error.Message})");
                    }
                }
            }
        }
        else
        {
            output.WriteLine($"tunnels: unavailable ({tunnels.Error.Message})");
        }

        output.WriteLine("result: ok");
        return 0;
    }

    internal static async Task<string> DescribeExecutablesAsync(
        IProcessRunner runner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(runner);

        (string Label, string Executable, string[] Arguments)[] tools =
        [
            (WireGuardCommand.WireGuardExecutable, WireGuardCommand.WireGuardExecutable, ["--version"]),
            ("nmcli", "nmcli", ["--version"]),
            ("resolvectl", "resolvectl", ["--version"]),
            (Path.GetFileName(PkexecRootActionService.PkexecPath), PkexecRootActionService.PkexecPath, ["--version"]),
            (Path.GetFileName(PkexecRootActionService.HelperPath), PkexecRootActionService.HelperPath, ["--help"]),
        ];
        var described = new List<string>(tools.Length);
        foreach (var (label, executable, arguments) in tools)
        {
            var result = await runner
                .RunAsync(new ProcessRequest(executable, arguments), cancellationToken)
                .ConfigureAwait(false);
            described.Add(result.Started && result.ExitCode == 0
                ? string.Concat(label, " (ok)")
                : string.Concat(label, " (missing)"));
        }

        return string.Join(", ", described);
    }
}
