// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace VpnManager.Core.Presentation;

public sealed record ImportDefaults(string SourcePath, string TunnelName, string DisplayName);

public sealed record ImportChoice(string TunnelName, string DisplayName, bool RemoveSource);
