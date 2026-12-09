using System.Text.Json;
using System.Text.Json.Serialization;
using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.State;

public sealed class NetworkManagerDnsModeJsonConverter : JsonConverter<NetworkManagerDnsMode>
{
    public override NetworkManagerDnsMode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String when TryParseName(reader.GetString(), out var named) => named,
            JsonTokenType.Number when reader.TryGetInt32(out var number) && Enum.IsDefined((NetworkManagerDnsMode)number) => (NetworkManagerDnsMode)number,
            _ => NetworkManagerDnsMode.Profile,
        };

    public override void Write(Utf8JsonWriter writer, NetworkManagerDnsMode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStringValue(value.ToString());
    }

    private static bool TryParseName(string? text, out NetworkManagerDnsMode mode)
    {
        if (Enum.TryParse(text, ignoreCase: true, out mode) && Enum.IsDefined(mode))
        {
            return true;
        }

        mode = NetworkManagerDnsMode.Profile;
        return false;
    }
}
