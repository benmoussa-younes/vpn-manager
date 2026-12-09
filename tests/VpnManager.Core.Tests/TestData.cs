using VpnManager.Core.Configuration;
using VpnManager.Core.Model;

namespace VpnManager.Core.Tests;

internal static class TestData
{
    internal const string InterfacePrivateKey = "yAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=";

    internal const string PeerOneKey = "xTIBA5rboUvnH4htodjb6e697QjLERt1NAB4mZqp8Dg=";

    internal const string PeerTwoKey = "AAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=";

    internal const string PresharedKey = "FpCyhws9cxwWoV4xELtfJvjJN+zQVRPISllRWgeopVE=";

    internal const string DerivedPublicKey = "BAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=";

    internal const string SampleConfigText = """
        [Interface]
        # Name = wg0
        Address = 10.10.0.11/32
        DNS = 10.10.0.1
        MTU = 1420
        Table = auto
        PrivateKey = yAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=
        ListenPort = 51820
        PreUp = WG_INTERFACE=wg0 /usr/local/sbin/kill-switch.sh check
        PostUp = WG_INTERFACE=wg0 /usr/local/sbin/kill-switch.sh add
        PostDown = WG_INTERFACE=wg0 /usr/local/sbin/kill-switch.sh delete

        [Peer]
        # Name = peer-one
        PublicKey = xTIBA5rboUvnH4htodjb6e697QjLERt1NAB4mZqp8Dg=
        AllowedIPs = 10.10.0.0/24
        Endpoint = vpn.example.com:51820
        PersistentKeepalive = 25

        [Peer]
        # Name = peer-two
        PublicKey = AAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=
        PresharedKey = FpCyhws9cxwWoV4xELtfJvjJN+zQVRPISllRWgeopVE=
        AllowedIPs = 10.10.0.0/24, 0.0.0.0/0
        """;

    internal const string SampleShowText = """
        interface: wg0
          public key: xTIBA5rboUvnH4htodjb6e697QjLERt1NAB4mZqp8Dg=
          private key: (hidden)
          listening port: 51820

        peer: AAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=
          preshared key: (hidden)
          endpoint: vpn.example.com:51820
          allowed ips: 10.10.0.0/24, 0.0.0.0/0
          latest handshake: 1 minute, 20 seconds ago
          transfer: 1.21 KiB received, 3.50 MiB sent
          persistent keepalive: every 25 seconds

        peer: BAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=
          endpoint: 203.0.113.9:51820
          allowed ips: 10.10.0.0/24
          latest handshake: Now
          transfer: 0 B received, 0 B sent
          persistent keepalive: off
        """;

    internal static TunnelConfiguration ValidConfiguration() => new()
    {
        Name = "wg0",
        Interface = new InterfaceSettings
        {
            PrivateKey = SecretKey.FromValue(InterfacePrivateKey),
            Addresses = ["10.10.0.11/32"],
            Dns = ["10.10.0.1"],
            Mtu = 1420,
            ListenPort = 51820,
        },
        Peers =
        [
            new PeerConfiguration
            {
                PublicKey = PeerOneKey,
                AllowedIPs = ["10.10.0.0/24"],
                Endpoint = "vpn.example.com:51820",
                PersistentKeepalive = 25,
            },
        ],
    };

    internal static PeerConfiguration ValidPeer() => new()
    {
        PublicKey = PeerOneKey,
        AllowedIPs = ["0.0.0.0/0"],
        Endpoint = "vpn.example.com:51820",
        PersistentKeepalive = 25,
    };

    internal static TunnelConfiguration SampleConfiguration()
    {
        var parsed = WireGuardConfigParser.Parse("wg0", SampleConfigText);
        Xunit.Assert.True(parsed.IsSuccess, parsed.IsFailure ? parsed.Error.Message : string.Empty);
        return parsed.Value;
    }
}
