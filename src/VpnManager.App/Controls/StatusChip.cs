using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;

namespace VpnManager.App.Controls;

public sealed class StatusChip : UserControl
{
    private readonly Ellipse _dot;
    private readonly TextBlock _text;

    public StatusChip()
    {
        _dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };

        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { _dot, _text },
        };

        Clear();
    }

    public string State { get; private set; } = string.Empty;

    public void Show(string state)
    {
        ArgumentNullException.ThrowIfNull(state);

        State = state;
        _text.Text = state;

        ThemeResources.Bind(_dot, Shape.FillProperty, state switch
        {
            "Up" => "SuccessBrush",
            "Unknown" => "WarningBrush",
            _ => "MutedForegroundBrush",
        });

        IsVisible = state.Length > 0;
    }

    public void Clear()
    {
        State = string.Empty;
        _text.Text = string.Empty;
        IsVisible = false;
    }
}
