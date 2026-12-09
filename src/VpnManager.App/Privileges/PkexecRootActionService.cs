using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.Process;

namespace VpnManager.App.Privileges;

internal interface IRootActionService
{
    bool IsAvailable { get; }

    Task<Result<string>> SetSrcValidMarkAsync(CancellationToken cancellationToken = default);
}

internal sealed class PkexecRootActionService : IRootActionService
{
    internal const string HelperPath = "/usr/lib/vpn-manager/vpn-manager-helper";
    internal const string PkexecPath = "/usr/bin/pkexec";
    internal const string Verb = "sysctl-src-valid-mark";

    private readonly IProcessRunner _runner;

    internal PkexecRootActionService(IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public bool IsAvailable => File.Exists(HelperPath) && File.Exists(PkexecPath);

    public async Task<Result<string>> SetSrcValidMarkAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
        {
            return Result<string>.Failure(new CoreError(
                "privilege.helper_unavailable",
                "The VPN Manager helper or pkexec is not installed."));
        }

        var result = await _runner.RunAsync(BuildRequest(), cancellationToken).ConfigureAwait(false);
        if (!result.Started)
        {
            return Result<string>.Failure(WireGuardErrors.ToolsUnavailable("pkexec"));
        }

        if (result.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError)
                ? "polkit refused or the helper failed"
                : result.StandardError.Trim();
            return Result<string>.Failure(new CoreError("privilege.refused", detail));
        }

        return Result<string>.Success("src_valid_mark=1");
    }

    internal static ProcessRequest BuildRequest() => new(PkexecPath, [HelperPath, Verb]);
}
