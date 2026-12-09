namespace VpnManager.Core.Process;

public sealed record ProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? StandardInput = null,
    IReadOnlyDictionary<string, string>? Environment = null)
{
    public override string ToString() =>
        $"ProcessRequest {{ FileName = {FileName}, ArgumentCount = {Arguments.Count}, " +
        $"StandardInput = {(StandardInput is null ? "null" : "[redacted]")}, " +
        $"EnvironmentCount = {Environment?.Count ?? 0} }}";
}

public sealed record ProcessResult(bool Started, int ExitCode, string StandardOutput, string StandardError)
{
    public static ProcessResult NotStarted(string message) => new(false, -1, string.Empty, message);

    public static ProcessResult Completed(int exitCode, string standardOutput, string standardError) =>
        new(true, exitCode, standardOutput, standardError);
}

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default);
}
