namespace VpnManager.App;

internal static class LaunchOptions
{
    internal const string ConfigDirectoryFlag = "--config-dir";

    internal const string ReadOnlyFlag = "--read-only";

    internal static bool IsReadOnly(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.Contains(ReadOnlyFlag, StringComparer.Ordinal);
    }

    internal static string? ReadValue(string[] arguments, string name)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var index = Array.IndexOf(arguments, name);
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }
}
