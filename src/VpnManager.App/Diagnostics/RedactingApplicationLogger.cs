// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Diagnostics;
using Core.Security;

namespace VpnManager.App.Diagnostics;

/// <summary>
/// Scrubs the common secret shapes from every line before it reaches the durable
/// application log. The crash log already redacts through the Core diagnostics;
/// this covers the path the product writes itself.
/// </summary>
internal sealed class RedactingApplicationLogger : IApplicationLogger
{
    private readonly IApplicationLogger _inner;

    internal RedactingApplicationLogger(IApplicationLogger inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc />
    public void Log(LogLevel level, string message) => _inner.Log(level, SecretRedaction.Scrub(message));

    /// <inheritdoc />
    public void Dispose()
    {
        // WHY: the host owns the inner sink and disposes it with the session.
    }
}
