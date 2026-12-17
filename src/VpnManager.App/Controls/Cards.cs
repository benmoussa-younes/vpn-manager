// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;

namespace VpnManager.App.Controls;

internal static class Cards
{
    internal static Border Create(string heading, params Control[] content) =>
        Create(new TextBlock { Text = heading, Classes = { "heading" } }, content);

    internal static Border Create(Control heading, params Control[] content)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(content);

        var stack = new StackPanel { Spacing = 12, Children = { heading } };
        foreach (var item in content)
        {
            stack.Children.Add(item);
        }

        return new Border { Classes = { "card" }, Child = stack };
    }
}
