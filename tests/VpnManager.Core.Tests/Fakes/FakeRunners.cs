using Core.Results;
using VpnManager.Core.Process;
using VpnManager.Core.Runtime;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Func<ProcessRequest, ProcessResult> _responder;

    internal FakeProcessRunner(Func<ProcessRequest, ProcessResult> responder) => _responder = responder;

    internal List<ProcessRequest> Requests { get; } = [];

    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(_responder(request));
    }

    internal static FakeProcessRunner NotStarted() => new(_ => ProcessResult.NotStarted("No such file or directory"));

    internal static FakeProcessRunner Exiting(int exitCode, string stdout = "", string stderr = "") =>
        new(_ => ProcessResult.Completed(exitCode, stdout, stderr));
}

internal sealed class FakeWireGuardCommandRunner : IWireGuardCommandRunner
{
    private readonly Func<WireGuardCommand, Result<CommandOutput>> _responder;

    internal FakeWireGuardCommandRunner(Func<WireGuardCommand, Result<CommandOutput>> responder) => _responder = responder;

    internal List<WireGuardCommand> Commands { get; } = [];

    internal IEnumerable<WireGuardCommand> CommandsEndingWith(string argument) =>
        Commands.Where(command => command.Arguments.Count > 0 && command.Arguments[^1] == argument);

    public Task<Result<CommandOutput>> RunAsync(WireGuardCommand command, CancellationToken cancellationToken = default)
    {
        Commands.Add(command);
        return Task.FromResult(_responder(command));
    }

    internal static FakeWireGuardCommandRunner Returning(string stdout) =>
        new(_ => Result<CommandOutput>.Success(new CommandOutput(0, stdout, string.Empty)));

    internal static FakeWireGuardCommandRunner Failing(CoreError error) =>
        new(_ => Result<CommandOutput>.Failure(error));

    internal static FakeWireGuardCommandRunner ByVerb(
        string showOutput,
        string interfacesOutput,
        Func<WireGuardCommand, Result<CommandOutput>?>? fallback = null) =>
        new(command =>
        {
            if (command.Arguments.Count > 0 && command.Arguments[0] == "show")
            {
                return command.Arguments.Count == 2 && command.Arguments[1] == "interfaces"
                    ? Result<CommandOutput>.Success(new CommandOutput(0, interfacesOutput, string.Empty))
                    : Result<CommandOutput>.Success(new CommandOutput(0, showOutput, string.Empty));
            }

            return fallback?.Invoke(command) ?? Result<CommandOutput>.Success(new CommandOutput(0, string.Empty, string.Empty));
        });

    internal static FakeWireGuardCommandRunner FromResponder(Func<WireGuardCommand, Result<CommandOutput>> responder) => new(responder);
}
