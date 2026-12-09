// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Diagnostics;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeApplicationLogger : IApplicationLogger
{
    internal List<(LogLevel Level, string Message)> Entries { get; } = [];

    public void Log(LogLevel level, string message) => Entries.Add((level, message));

    public void Dispose()
    {
    }
}
