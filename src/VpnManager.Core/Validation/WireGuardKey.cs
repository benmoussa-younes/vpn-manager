using System.Diagnostics.CodeAnalysis;

namespace VpnManager.Core.Validation;

public static class WireGuardKey
{
    public const int KeyBytes = 32;

    public const int EncodedLength = 44;

    public static bool IsValid([NotNullWhen(true)] string? value)
    {
        if (value is null || value.Length != EncodedLength)
        {
            return false;
        }

        foreach (var character in value)
        {
            var isBase64 = char.IsAsciiLetterOrDigit(character) || character is '+' or '/' or '=';
            if (!isBase64)
            {
                return false;
            }
        }

        Span<byte> decoded = stackalloc byte[KeyBytes + 4];
        return Convert.TryFromBase64String(value, decoded, out var written) && written == KeyBytes;
    }
}
