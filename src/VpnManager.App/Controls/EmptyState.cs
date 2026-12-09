using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace VpnManager.App.Controls;

public sealed class EmptyState : UserControl
{
    private readonly TextBlock _heading;
    private readonly TextBlock _detail;
    private readonly Button _action;

    public EmptyState()
    {
        _heading = new TextBlock
        {
            Classes = { "heading" },
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        _detail = new TextBlock
        {
            Classes = { "muted" },
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        };

        _action = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, 0),
            IsVisible = false,
        };
        _action.Click += (_, _) => ActionRequested?.Invoke();

        Content = new StackPanel
        {
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _heading, _detail, _action },
        };
    }

    public event Action? ActionRequested;

    public void Configure(string heading, string detail, string actionLabel = "")
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(actionLabel);

        _heading.Text = heading;
        _detail.Text = detail;
        _action.Content = actionLabel;
        _action.IsVisible = actionLabel.Length > 0;
    }

    public string Heading => _heading.Text ?? string.Empty;

    public string Detail => _detail.Text ?? string.Empty;

    internal Button ActionButton => _action;

    public string ActionLabel => _action.IsVisible ? _action.Content?.ToString() ?? string.Empty : string.Empty;
}
