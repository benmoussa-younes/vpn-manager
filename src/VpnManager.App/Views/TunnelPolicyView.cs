using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Core.Mvp.Composition;
using Core.Mvp.Presentation;
using Core.Mvp.Views;
using Core.Results;
using VpnManager.App.Controls;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Presentation;

namespace VpnManager.App.Views;

public sealed class TunnelPolicyView : UserControl, IView
{
    private const double LabelColumn = 140;

    private readonly TextBlock _tunnel;
    private readonly CheckBox _reconnect;
    private readonly ComboBox _mode;
    private readonly TextBox _search;
    private string _name = string.Empty;
    private bool _loading;
    private bool _loadedReconnect;
    private int _loadedMode = (int)NetworkManagerDnsMode.Profile;

    public TunnelPolicyView()
    {
        _tunnel = new TextBlock
        {
            Classes = { "muted" },
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        _reconnect = new CheckBox { Content = "Reconnect automatically after a network change" };
        _mode = new ComboBox
        {
            ItemsSource = new[]
            {
                "Profile DNS",
                "System DNS",
                "Split DNS",
            },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _search = new TextBox
        {
            PlaceholderText = "corp.example, lab.example (split DNS only)",
        };

        var column = new StackPanel
        {
            Spacing = 16,
            Children =
            {
                Card(
                    "Policy",
                    Row("Tunnel", _tunnel),
                    Row("Reconnection", _reconnect),
                    Row("DNS mode", _mode),
                    Row("Search domains", _search)),
                new TextBlock
                {
                    Text = "Profile DNS uses the DNS servers written in the configuration for every name. System DNS leaves the resolver untouched. Split DNS sends only the listed domains to the VPN.",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap,
                },
            },
        };

        column.HorizontalAlignment = HorizontalAlignment.Stretch;
        Content = column;

        _reconnect.IsCheckedChanged += (_, _) =>
        {
            if (_loading || _reconnect.IsChecked == _loadedReconnect)
            {
                return;
            }

            OnChanged();
        };
        _mode.SelectionChanged += (_, _) =>
        {
            UpdateSearchEnabled();

            if (_loading || _mode.SelectedIndex == _loadedMode)
            {
                return;
            }

            OnChanged();
        };
        _search.LostFocus += (_, _) => OnChanged();
        _search.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                OnChanged();
            }
        };

        UpdateSearchEnabled();
    }

    public event Action? Changed;

    public event Action<TunnelPolicyInput>? SaveRequested;

    public event Action? CancelRequested;

    internal CheckBox ReconnectBox => _reconnect;

    internal ComboBox ModeBox => _mode;

    internal TextBox SearchBox => _search;

    internal string TunnelName => _name;

    public void Load(TunnelPolicySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _loading = true;
        try
        {
            _name = snapshot.Name;
            _tunnel.Text = snapshot.Name;
            _loadedReconnect = snapshot.AutoReconnect;
            _reconnect.IsChecked = _loadedReconnect;
            _loadedMode = (int)snapshot.DnsMode;
            _mode.SelectedIndex = _loadedMode;
            _search.Text = string.Join(", ", snapshot.SearchDomains);
            UpdateSearchEnabled();
        }
        finally
        {
            _loading = false;
        }

        _reconnect.Focus();
    }

    private bool _dnsLocked;

    internal void SetDnsLocked(bool locked)
    {
        _dnsLocked = locked;
        _mode.IsEnabled = !locked;
        UpdateSearchEnabled();
    }

    private void UpdateSearchEnabled()
    {
        _search.IsEnabled = !_dnsLocked && _mode.SelectedIndex == (int)NetworkManagerDnsMode.Split;
    }

    private void OnChanged()
    {
        if (!_loading)
        {
            Changed?.Invoke();
        }
    }

    public TunnelPolicyInput ReadInput() => new(
        _name,
        _reconnect.IsChecked == true,
        (NetworkManagerDnsMode)Math.Clamp(_mode.SelectedIndex, 0, 3),
        ParseDomains(_search.Text ?? string.Empty));

    public bool HandleCommand(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        switch (id)
        {
            case "policy.save":
                SaveRequested?.Invoke(ReadInput());
                return true;
            case "policy.cancel":
                CancelRequested?.Invoke();
                return true;
            default:
                return false;
        }
    }

    public void PublishSnapshot(IViewHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        host.SetSnapshot(new ShellSnapshot(
            "Policy",
            string.Concat("Reconnection and DNS for '", _name, "'."),
            new CommandSet(
            [
                new AppCommand("policy.save", "Save", IconKey: "IconSave", ToolTip: "Apply the policy", Shortcut: "Ctrl+S", Group: "primary"),
                new AppCommand("policy.cancel", "Cancel", IconKey: "IconClose", ToolTip: "Cancel", Shortcut: "Escape", Group: "dismiss"),
            ])));
    }

    public void SetBusy(bool busy)
    {
    }

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

    }

    private static string[] ParseDomains(string text) => text
        .Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Border Card(string heading, params Control[] rows)
    {
        var stack = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = heading, Classes = { "heading" } },
            },
        };

        foreach (var row in rows)
        {
            stack.Children.Add(row);
        }

        var border = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = ThemeResources.Corner("SurfaceCornerRadius"),
            Padding = new Thickness(16),
            Child = stack,
        };

        ThemeResources.Bind(border, Border.BackgroundProperty, "SurfaceBrush");
        ThemeResources.Bind(border, Border.BorderBrushProperty, "BorderBrush");
        return border;
    }

    private static Grid Row(string label, Control control)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{LabelColumn},*") };
        var caption = new TextBlock
        {
            Text = label,
            Classes = { "muted" },
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetLabeledBy(control, caption);
        Grid.SetColumn(caption, 0);
        Grid.SetColumn(control, 1);
        grid.Children.Add(caption);
        grid.Children.Add(control);
        return grid;
    }
}
