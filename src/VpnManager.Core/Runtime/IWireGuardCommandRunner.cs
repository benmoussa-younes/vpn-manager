using Core.Results;

namespace VpnManager.Core.Runtime;

public interface IWireGuardCommandRunner
{
    Task<Result<CommandOutput>> RunAsync(WireGuardCommand command, CancellationToken cancellationToken = default);
}
