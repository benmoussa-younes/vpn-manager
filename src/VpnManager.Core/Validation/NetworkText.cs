using System.Globalization;
using System.Net;

namespace VpnManager.Core.Validation;

public static class NetworkText
{
    public static bool IsValidAddressOrPrefix(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var slash = value.IndexOf('/', StringComparison.Ordinal);
        var addressText = slash < 0 ? value : value[..slash];
        var prefixLength = -1;

        if (slash >= 0)
        {
            var prefixText = value[(slash + 1)..];
            if (!int.TryParse(prefixText, out prefixLength))
            {
                return false;
            }
        }

        if (!IPAddress.TryParse(addressText, out var address))
        {
            return false;
        }

        var maximumPrefix = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
        return slash < 0 || (prefixLength >= 0 && prefixLength <= maximumPrefix);
    }

    public static bool IsValidEndpoint(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string host;
        string portText;

        if (value[0] == '[')
        {
            var closing = value.IndexOf(']', StringComparison.Ordinal);
            if (closing <= 1 || closing + 1 >= value.Length || value[closing + 1] != ':')
            {
                return false;
            }

            host = value[1..closing];
            portText = value[(closing + 2)..];
        }
        else
        {
            var colon = value.LastIndexOf(':');
            if (colon <= 0 || colon == value.Length - 1)
            {
                return false;
            }

            host = value[..colon];
            portText = value[(colon + 1)..];

            if (host.Contains(':', StringComparison.Ordinal))
            {
                return false;
            }
        }

        if (host.Length == 0 || !IsUsableHostText(host))
        {
            return false;
        }

        return int.TryParse(portText, out var port) && port is >= 1 and <= 65535;
    }

    public static bool IsValidDnsEntry(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return IPAddress.TryParse(value, out _) || IsUsableHostText(value) || IsRoutingDomain(value);
    }

    public static bool IsRoutingDomain(string? value) =>
        value is { Length: > 1 } && value[0] == '~' && IsUsableHostText(value[1..]);

    public static bool IsValidTableValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return string.Equals(value, "auto", StringComparison.Ordinal)
            || string.Equals(value, "off", StringComparison.Ordinal)
            || uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }

    public static bool IsValidFwMark(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (string.Equals(value, "off", StringComparison.Ordinal))
        {
            return true;
        }

        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            var hexadecimal = value[2..];
            return hexadecimal.Length is > 0 and <= 8
                && uint.TryParse(hexadecimal, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
        }

        return uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }

    private static bool IsUsableHostText(string value)
    {
        foreach (var character in value)
        {
            var allowed = char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' or ':';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }
}
