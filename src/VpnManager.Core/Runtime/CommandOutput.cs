namespace VpnManager.Core.Runtime;

public sealed record CommandOutput(int ExitCode, string StandardOutput, string StandardError);
