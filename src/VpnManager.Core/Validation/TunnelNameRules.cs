using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace VpnManager.Core.Validation;

public static class TunnelNameRules
{
    public const int MaximumLength = 15;

    public static bool IsValid([NotNullWhen(true)] string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaximumLength)
        {
            return false;
        }

        if (name[0] == '-')
        {
            return false;
        }

        foreach (var character in name)
        {
            var allowed = char.IsAsciiLetterOrDigit(character) || character is '_' or '=' or '+' or '.' or '-';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsConfined([NotNullWhen(true)] string? name) =>
        IsValid(name) && !name.Contains("..", StringComparison.Ordinal);

    public static string FromFileStem(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);

        var builder = new StringBuilder(stem.Length);
        foreach (var character in stem)
        {
            var allowed = char.IsAsciiLetterOrDigit(character) || character is '_' or '=' or '+' or '.' or '-';
            builder.Append(allowed ? character : '-');
        }

        var candidate = builder.ToString().TrimStart('-');
        if (candidate.Length > MaximumLength)
        {
            candidate = candidate[..MaximumLength];
        }

        candidate = candidate.TrimEnd('-');
        return candidate.Length == 0 ? "vpn" : candidate;
    }
}
