using System.Diagnostics.CodeAnalysis;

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
}
