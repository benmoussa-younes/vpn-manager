using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;

namespace VpnManager.App.Controls;

internal static class ThemeResources
{
    internal static void Bind(AvaloniaObject target, AvaloniaProperty property, string key)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(property);

        target.Bind(property, new DynamicResourceExtension(key));
    }

    internal static CornerRadius Corner(string key) =>
        Application.Current is { } application && application.TryFindResource(key, out var value) && value is CornerRadius radius
            ? radius
            : default;
}
