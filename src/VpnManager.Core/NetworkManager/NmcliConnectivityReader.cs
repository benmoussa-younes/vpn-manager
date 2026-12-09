using VpnManager.Core.Process;

namespace VpnManager.Core.NetworkManager;

public sealed class NmcliConnectivityReader : IConnectivityReader
{
    private const string Executable = "nmcli";

    private readonly IProcessRunner _runner;

    public NmcliConnectivityReader(IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<NetworkConnectivity> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _runner
                .RunAsync(new ProcessRequest(Executable, ["-t", "-f", "CONNECTIVITY,STATE", "general"]), cancellationToken)
                .ConfigureAwait(false);

            return result.Started && result.ExitCode == 0 ? Parse(result.StandardOutput) : NetworkConnectivity.Unknown;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return NetworkConnectivity.Unknown;
        }
    }

    public static NetworkConnectivity Parse(string? output)
    {
        var text = output?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return NetworkConnectivity.Unknown;
        }

        var fields = text.Split(':');
        var connectivity = fields[0].Trim().ToLowerInvariant();
        if (fields.Length > 1 && fields[1].Trim().ToLowerInvariant() is "asleep" or "disconnected" or "disconnecting")
        {
            return NetworkConnectivity.None;
        }

        return connectivity switch
        {
            "full" => NetworkConnectivity.Full,
            "limited" => NetworkConnectivity.Limited,
            "portal" => NetworkConnectivity.Portal,
            "none" => NetworkConnectivity.None,
            _ => NetworkConnectivity.Unknown,
        };
    }
}
