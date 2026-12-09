// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Diagnostics;
using VpnManager.App.Diagnostics;
using VpnManager.App.Tests.Fakes;

namespace VpnManager.App.Tests;

public sealed class RedactingApplicationLoggerTests
{
    [Fact]
    public void A_secret_shaped_value_is_scrubbed_before_the_log()
    {
        var inner = new FakeLogger();
        var logger = new RedactingApplicationLogger(inner);

        logger.Log(LogLevel.Warning, "PrivateKey = abc123");

        var entry = Assert.Single(inner.Entries);
        Assert.DoesNotContain("abc123", entry.Message, StringComparison.Ordinal);
    }
}
