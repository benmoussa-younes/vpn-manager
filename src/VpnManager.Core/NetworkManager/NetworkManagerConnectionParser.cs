using System.Text;

namespace VpnManager.Core.NetworkManager;

public sealed record NetworkManagerConnectionEntry(string Name, string Type, bool IsActive);

public static class NetworkManagerConnectionParser
{
    public static IReadOnlyList<NetworkManagerConnectionEntry> ParseConnectionList(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var entries = new List<NetworkManagerConnectionEntry>();

        foreach (var line in Lines(output))
        {
            var fields = SplitTerse(line);
            if (fields.Count < 3)
            {
                continue;
            }

            entries.Add(new NetworkManagerConnectionEntry(fields[0], fields[1], ParseYesNo(fields[2])));
        }

        return entries;
    }

    public static string? ReadProperty(string output, string key)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var prefix = string.Concat(key, ":");
        foreach (var line in Lines(output))
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                return line[prefix.Length..].Trim();
            }
        }

        return null;
    }

    public static IReadOnlyList<string> ReadPermissions(string output)
    {
        var value = ReadProperty(output, "connection.permissions");
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        return value
            .Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static IReadOnlyList<string> SplitTerse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var fields = new List<string>();
        var current = new StringBuilder();

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '\\' && index + 1 < line.Length)
            {
                current.Append(line[++index]);
                continue;
            }

            if (character == ':')
            {
                fields.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        fields.Add(current.ToString());
        return fields;
    }

    private static bool ParseYesNo(string value) => string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
