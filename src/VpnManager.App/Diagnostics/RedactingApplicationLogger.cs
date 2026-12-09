// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Diagnostics;
using Core.Security;

namespace VpnManager.App.Diagnostics;

internal sealed class RedactingApplicationLogger : IApplicationLogger
{
    private readonly IApplicationLogger _inner;

    internal RedactingApplicationLogger(IApplicationLogger inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public void Log(LogLevel level, string message) => _inner.Log(level, SecretRedaction.Scrub(message));

    public void Dispose()
    {
    }
}
