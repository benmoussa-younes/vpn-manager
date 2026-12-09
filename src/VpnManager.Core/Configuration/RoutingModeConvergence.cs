using Core.Results;
using VpnManager.Core.Model;

namespace VpnManager.Core.Configuration;

public static class RoutingModeConvergence
{
    public const string FullTable = "auto";

    public const int FullFwMarkValue = 51820;

    public static IReadOnlyList<string> FullAllowedIPs { get; } = ["0.0.0.0/0", "::/0"];

    public static TunnelRoutingMode Detect(TunnelConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var first = configuration.Peers.Count > 0 ? configuration.Peers[0] : null;
        return first is not null && HasDefaultRoute(first.AllowedIPs)
            ? TunnelRoutingMode.Full
            : TunnelRoutingMode.Split;
    }

    public static Result<TunnelConfiguration> Apply(
        TunnelConfiguration configuration,
        TunnelRoutingMode mode,
        IReadOnlyList<string>? splitAllowedIps = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var peers = configuration.Peers.ToArray();

        if (mode == TunnelRoutingMode.Full)
        {
            var settings = configuration.Interface with
            {
                Table = FullTable,
                FwMark = FullFwMarkValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };

            if (peers.Length > 0)
            {
                peers[0] = peers[0] with { AllowedIPs = FullAllowedIPs };
            }

            return Result<TunnelConfiguration>.Success(configuration with { Interface = settings, Peers = peers });
        }

        var first = peers.Length > 0 ? peers[0] : null;
        var mesh = Normalize(splitAllowedIps);

        if (mesh.Length == 0 && first is not null && HasDefaultRoute(first.AllowedIPs))
        {
            return Result<TunnelConfiguration>.Failure(WireGuardErrors.Validation(
                WireGuardErrorCodes.RoutingModeSplitMissingAllowedIps,
                "Switching to split needs the mesh AllowedIPs to replace the default route; the tunnel still routes everything."));
        }

        var splitSettings = configuration.Interface with { Table = null, FwMark = null };
        if (first is not null && mesh.Length > 0)
        {
            peers[0] = first with { AllowedIPs = mesh };
        }

        return Result<TunnelConfiguration>.Success(configuration with { Interface = splitSettings, Peers = peers });
    }

    private static bool HasDefaultRoute(IReadOnlyList<string> allowedIPs) =>
        allowedIPs
            .SelectMany(Split)
            .Any(token => token.EndsWith("/0", StringComparison.Ordinal));

    private static string[] Normalize(IReadOnlyList<string>? values) =>
        values is null
            ? []
            : values.SelectMany(Split).ToArray();

    private static IEnumerable<string> Split(string value) =>
        value.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
