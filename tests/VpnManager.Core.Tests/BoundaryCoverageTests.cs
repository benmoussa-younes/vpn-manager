using VpnManager.Core.NetworkManager;
using VpnManager.Core.Process;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

public sealed class BoundaryCoverageTests
{
    [Fact]
    public async Task An_executable_that_cannot_start_is_reported_not_started()
    {
        var result = await new SystemProcessRunner()
            .RunAsync(new ProcessRequest("/nonexistent/wgm-no-such-binary", []));

        Assert.False(result.Started);
    }

    [Fact]
    public async Task An_nmcli_import_failure_is_reported()
    {
        var runner = new FakeProcessRunner(request =>
            request.Arguments.Contains("import")
                ? ProcessResult.Completed(1, string.Empty, "the import failed")
                : ProcessResult.Completed(0, string.Empty, string.Empty));
        var connections = new NmcliNetworkManagerConnections(runner);

        var result = await connections.EnsureAsync("wgtest", "wgtest", "/tmp/wgtest.conf", "workstation");

        Assert.True(result.IsFailure);
    }
}
