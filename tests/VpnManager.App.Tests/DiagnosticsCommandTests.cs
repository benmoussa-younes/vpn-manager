using VpnManager.App.Diagnostics;
using VpnManager.App.Privileges;
using VpnManager.Core.Process;

namespace VpnManager.App.Tests;

public sealed class DiagnosticsCommandTests
{
    [Fact]
    public async Task The_required_executables_are_probed_and_reported()
    {
        var runner = new ToolProbeRunner(tool => tool == "resolvectl"
            ? ProcessResult.NotStarted("No such file or directory")
            : ProcessResult.Completed(0, "version\n", string.Empty));

        var described = await DiagnosticsCommand.DescribeExecutablesAsync(runner);

        Assert.Equal(
            "wg (ok), nmcli (ok), resolvectl (missing), pkexec (ok), vpn-manager-helper (ok)",
            described);
        Assert.All(runner.Requests, request => Assert.Equal(
            request.FileName == PkexecRootActionService.HelperPath ? ["--help"] : ["--version"],
            request.Arguments));
    }

    private sealed class ToolProbeRunner(Func<string, ProcessResult> responder) : IProcessRunner
    {
        internal List<ProcessRequest> Requests { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(responder(request.FileName));
        }
    }
}
