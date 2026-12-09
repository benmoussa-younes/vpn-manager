using VpnManager.Core.Storage;

namespace VpnManager.Core.Runtime;

public static class Ipv6Host
{
    private const string DefaultPath = "/proc/net/if_inet6";

    public static bool HasGlobalAddress(IConfigFileSystem fileSystem, string path = DefaultPath)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var read = fileSystem.ReadAllText(path);
        return read.TryGetValue(out var text) && TryHasGlobalAddress(text);
    }

    public static bool TryHasGlobalAddress(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (var raw in text.Split('\n'))
        {
            var fields = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 4 && string.Equals(fields[3], "00", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
