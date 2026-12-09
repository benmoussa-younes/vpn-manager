using CoreProcessRequest = Core.Execution.ProcessRequest;

namespace VpnManager.Core.Process;

public sealed class SystemProcessRunner : IProcessRunner
{
    private readonly global::Core.Platform.Linux.SystemProcessRunner _inner = new();

    public async Task<ProcessResult> RunAsync(
        ProcessRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var run = await _inner.RunAsync(
            new CoreProcessRequest(
                request.FileName,
                request.Arguments,
                request.StandardInput,
                request.Environment),
            cancellationToken).ConfigureAwait(false);

        if (run.TryGetError(out var error))
        {
            return ProcessResult.NotStarted(error.Message);
        }

        var completed = run.Value;
        return ProcessResult.Completed(completed.ExitCode, completed.StandardOutput, completed.StandardError);
    }
}
