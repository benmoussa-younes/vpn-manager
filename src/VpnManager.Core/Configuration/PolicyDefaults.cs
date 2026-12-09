// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;

namespace VpnManager.Core.Configuration;

public static class PolicyDefaults
{
    public static NetworkManagerDnsMode DnsMode(TunnelConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return configuration.Interface.Dns.Count > 0
            ? NetworkManagerDnsMode.Profile
            : NetworkManagerDnsMode.System;
    }
}
