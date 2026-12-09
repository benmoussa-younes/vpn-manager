using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.Process;

namespace VpnManager.Core.Runtime;

public sealed class WireGuardCommandRunner : IWireGuardCommandRunner
{
    private readonly IProcessRunner _processRunner;

    public WireGuardCommandRunner(IProcessRunner processRunner)
    {
        ArgumentNullException.ThrowIfNull(processRunner);
        _processRunner = processRunner;
    }

    public async Task<Result<CommandOutput>> RunAsync(WireGuardCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var request = new ProcessRequest(command.Executable, command.Arguments, command.StandardInput);
        var result = await _processRunner.RunAsync(request, cancellationToken).ConfigureAwait(false);

        if (!result.Started)
        {
            return Result<CommandOutput>.Failure(WireGuardErrors.ToolsUnavailable(command.Executable));
        }

        if (result.ExitCode != 0)
        {
            return Result<CommandOutput>.Failure(MapFailure(command, result));
        }

        return Result<CommandOutput>.Success(new CommandOutput(result.ExitCode, result.StandardOutput, result.StandardError));
    }

    internal static CoreError MapFailure(WireGuardCommand command, ProcessResult result)
    {
        var text = result.StandardError;

        if (Contains(text, "operation not permitted") ||
            Contains(text, "permission denied") ||
            Contains(text, "not permitted"))
        {
            return WireGuardErrors.CommandPermissionDenied(command.ToString(), text);
        }

        if (Contains(text, "no such device") || Contains(text, "does not exist"))
        {
            return WireGuardErrors.InterfaceNotFound(command.ToString());
        }

        return WireGuardErrors.CommandFailed(command.ToString(), result.ExitCode, text);
    }

    private static bool Contains(string text, string value) => text.Contains(value, StringComparison.OrdinalIgnoreCase);
}
