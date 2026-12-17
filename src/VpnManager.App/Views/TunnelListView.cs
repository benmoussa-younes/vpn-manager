using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Core.Mvp.Composition;
using Core.Mvp.Presentation;
using Core.Mvp.Services;
using Core.Mvp.Views;
using Core.Results;
using Core.UI.Adwaita;
using Core.UI.Controls;
using VpnManager.App.Controls;
using VpnManager.Core.Model;
using VpnManager.Core.Presentation;
using VpnManager.Core.Validation;

namespace VpnManager.App.Views;

public sealed class TunnelListView : UserControl, ITunnelListView, IBusyView
{
    private const string ReadOnlyMessage =
        "Read-only session: creating, editing, deleting and starting or stopping tunnels is disabled.";

    private const string EmptyHeading = "No tunnels yet";

    private const string EmptyDetail = "Import a WireGuard profile to get started.";

    private const string EmptyAction = "Import a profile\u2026";

    private const string SelectHeading = "No tunnel selected";

    private const string SelectDetail = "Choose a profile in the sidebar to view its state and settings.";

    internal const string ProductTitle = "VPN Manager";

    private readonly ListBox _tunnelList = new() { SelectionMode = SelectionMode.Single, Background = Brushes.Transparent };
    private readonly EmptyState _emptyState;
    private readonly TunnelEditorView _editor = new();
    private readonly TunnelPolicyView _policyView = new();
    private readonly TextBox _displayName = new() { PlaceholderText = "Leave blank to show the real name" };
    private string _paneTitle = string.Empty;
    private readonly Button _connect = new() { Classes = { "primary" }, Content = "Connect" };
    private readonly Button _save = new() { Classes = { "primary" }, Content = "Save" };
    private readonly Button _cancel = new() { Content = "Cancel" };
    private readonly Button _export = new() { Content = "Export" };
    private readonly Button _delete = new() { Classes = { "destructive" }, Content = "Delete" };
    private readonly BandwidthGraph _bandwidth = new() { Height = 96 };
    private readonly TextBlock _bandwidthDown = new() { Classes = { "muted" } };
    private readonly TextBlock _bandwidthUp = new() { Classes = { "muted" } };
    private readonly Border _bandwidthCard;
    private readonly Border _displayCard;
    private readonly Border _summaryCard;
    private readonly StatusChip _summaryState;
    private readonly TextBlock _summaryPeers;
    private readonly TextBlock _summarySource;
    private readonly ScrollViewer _pane;
    private readonly StackPanel _actionRow;
    private readonly StackPanel _documentActions;
    private readonly StackPanel _editorActions;
    private readonly Button _newButton;
    private readonly Button _importButton;
    private readonly Button _refreshButton;
    private readonly Grid _columns;
    private readonly StackPanel _rightColumn;
    private bool _wideLayout = true;
    private readonly List<string> _rowNames = [];
    private readonly Dictionary<string, (TextBlock Down, TextBlock Up)> _rowTransfers = new(StringComparer.Ordinal);
    private IApplicationHost? _host;
    private IFilePicker? _picker;
    private IReadOnlyList<TunnelListItem> _lastTunnels = [];
    private IReadOnlyDictionary<string, TransferView> _transfers = new Dictionary<string, TransferView>(StringComparer.Ordinal);
    private string? _selectedName;
    private string _status = string.Empty;
    private string? _notice;
    private string? _error;
    private string? _bandwidthName;
    private bool _suspendSelection;
    private bool _readOnly;
    private bool _busy;
    private bool _dirty;
    private bool _editorIsNew;
    private bool _editorReadOnly;

    public TunnelListView()
    {
        _tunnelList.SelectionChanged += OnTunnelSelectionChanged;

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        _emptyState = new EmptyState();
        UpdateEmptyState();
        _emptyState.ActionRequested += () => HandleCommand("import");
        _emptyState.IsVisible = true;

        _editor.SaveRequested += input => SaveRequested?.Invoke(input);
        _editor.CancelRequested += () => EditorCancelRequested?.Invoke();
        _editor.PeerAddRequested += () => EditorPeerAddRequested?.Invoke();
        _editor.PeerRemoveRequested += index => EditorPeerRemoveRequested?.Invoke(index);
        _editor.KeyPairRequested += () => EditorKeyPairRequested?.Invoke();
        _editor.Changed += () => MarkDirty(true);
        _editor.IsVisible = false;
        _policyView.Changed += () => PolicySubmitted?.Invoke(_policyView.ReadInput());
        _policyView.IsVisible = false;

        _displayName.LostFocus += (_, _) => CommitDisplayName();
        _displayName.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                CommitDisplayName();
            }
        };
        _displayCard = Cards.Create("Display name", _displayName);
        _displayCard.IsVisible = false;
        _summaryState = new() { HorizontalAlignment = HorizontalAlignment.Left };
        _summaryPeers = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        _summarySource = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        _summaryCard = Cards.Create(
            "NetworkManager connection",
            new FieldRow("State", _summaryState, 140),
            new FieldRow("Peers", _summaryPeers, 140),
            new FieldRow("Source", _summarySource, 140),
            new TextBlock
            {
                Text = "This connection lives in NetworkManager, not in the profile store. You can connect or disconnect it and watch its live bandwidth here.",
                Classes = { "muted" },
                TextWrapping = TextWrapping.Wrap,
            });
        _summaryCard.IsVisible = false;

        _connect.Click += (_, _) => ToggleSelectedTunnel();
        _save.Click += (_, _) => _editor.HandleCommand("editor.save");
        _cancel.Click += (_, _) => _editor.HandleCommand("editor.cancel");
        _export.Click += (_, _) => HandleCommand("export");
        _delete.Click += (_, _) => HandleCommand("delete");

        var documentActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { _export, _delete },
        };
        var editorActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { _cancel, _save },
        };
        var tunnelActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _connect, editorActions },
        };
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(tunnelActions, 1);
        actions.Children.Add(documentActions);
        actions.Children.Add(tunnelActions);

        var actionRule = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(24, 16, 24, 12),
            Child = actions,
        };
        ThemeResources.Bind(actionRule, Border.BorderBrushProperty, "RuleBrush");
        _actionRow = new StackPanel { Children = { actionRule } };
        _documentActions = documentActions;
        _editorActions = editorActions;

        var leftColumn = new StackPanel
        {
            Spacing = 0,
            Children = { _displayCard, _summaryCard, _editor, _policyView },
        };
        var bandwidthRates = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { _bandwidthDown, _bandwidthUp },
        };
        var bandwidthContent = new StackPanel
        {
            Spacing = 8,
            Children = { bandwidthRates, _bandwidth },
        };
        _bandwidthCard = Cards.Create("Bandwidth", bandwidthContent);
        _rightColumn = new StackPanel
        {
            Spacing = 0,
            Children = { _editor.PeersSection, _bandwidthCard },
        };
        _columns = new Grid();
        Grid.SetColumn(leftColumn, 0);
        Grid.SetColumn(_rightColumn, 1);
        _columns.Children.Add(leftColumn);
        _columns.Children.Add(_rightColumn);
        ApplyColumns(wide: true);

        var paneContent = new StackPanel
        {
            Spacing = 0,
            Margin = new Thickness(24, 16, 24, 24),
            Children = { _columns },
        };
        paneContent.MaxWidth = 1600;
        paneContent.HorizontalAlignment = HorizontalAlignment.Stretch;
        _pane = new ScrollViewer { Content = paneContent, IsVisible = false };
        _pane.SizeChanged += (_, _) => UpdateColumns(_pane.Bounds.Width);
        Grid.SetRow(_actionRow, 0);
        Grid.SetRow(_pane, 1);
        var paneGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        paneGrid.Children.Add(_actionRow);
        paneGrid.Children.Add(_pane);

        var newButton = IconButton("WgmNew", "New tunnel");
        newButton.Click += (_, _) => CreateRequested?.Invoke();
        var importButton = IconButton("WgmImport", "Import a profile…");
        importButton.Click += (_, _) => HandleCommand("import");
        var refreshButton = IconButton("WgmRefresh", "Refresh the list");
        refreshButton.Click += (_, _) => RefreshRequested?.Invoke();
        _newButton = newButton;
        _importButton = importButton;
        _refreshButton = refreshButton;

        var sidebarActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { newButton, importButton, refreshButton },
        };
        var sidebarHeading = new TextBlock
        {
            Text = "Profiles",
            Classes = { "title" },
            VerticalAlignment = VerticalAlignment.Center,
        };
        var sidebarHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(sidebarHeading, 0);
        Grid.SetColumn(sidebarActions, 1);
        sidebarHeader.Children.Add(sidebarHeading);
        sidebarHeader.Children.Add(sidebarActions);

        var sidebar = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 8,
            Margin = new Thickness(12, 16, 12, 16),
        };
        Grid.SetRow(sidebarHeader, 0);
        Grid.SetRow(_tunnelList, 1);
        sidebar.Children.Add(sidebarHeader);
        sidebar.Children.Add(_tunnelList);

        var separator = new Border { Width = 1 };
        ThemeResources.Bind(separator, Border.BackgroundProperty, "RuleBrush");

        var paneHost = new Panel();
        paneHost.Children.Add(paneGrid);
        paneHost.Children.Add(_emptyState);

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("300,1,*") };
        Grid.SetColumn(sidebar, 0);
        Grid.SetColumn(separator, 1);
        Grid.SetColumn(paneHost, 2);
        root.Children.Add(sidebar);
        root.Children.Add(separator);
        root.Children.Add(paneHost);

        Content = root;
    }

    public event Action<bool>? BusyChanged;

    public event Action? RefreshRequested;

    public event Action<string>? TunnelSelected;

    public event Action? CreateRequested;

    public event Action<string>? DeleteRequested;

    public event Action<TunnelRenameInput>? RenameSubmitted;

    public event Action<TunnelPolicyInput>? PolicySubmitted;

    public event Action<string>? ToggleRequested;

    public event Action<string>? ImportRequested;

    public event Action<string>? ProfileTextPasted;

    public event Action<string>? ExportRequested;

    public event Action<EditorInput>? SaveRequested;

    public event Action? EditorCancelRequested;

    public event Action? EditorPeerAddRequested;

    public event Action<int>? EditorPeerRemoveRequested;

    public event Action? EditorKeyPairRequested;

    public ListBox TunnelList => _tunnelList;

    internal EmptyState EmptyStateView => _emptyState;

    internal TunnelEditorView? OpenEditor => _editor;

    internal TunnelPolicyView PolicyView => _policyView;

    internal bool DisplayCardVisible => _displayCard.IsVisible;

    internal bool SummaryCardVisible => _summaryCard.IsVisible;

    internal TextBox DisplayNameBox => _displayName;

    internal Button ConnectButton => _connect;

    internal string PaneTitle => _paneTitle;

    internal Button SaveButton => _save;

    internal Button CancelButton => _cancel;

    internal Button NewButton => _newButton;

    internal Button ImportButton => _importButton;

    internal Button RefreshButton => _refreshButton;

    internal StackPanel ActionRow => _actionRow;

    internal BandwidthGraph Bandwidth => _bandwidth;

    internal string BandwidthSummary => string.Concat(_bandwidthDown.Text, "|", _bandwidthUp.Text);

    internal ScrollViewer DetailPane => _pane;

    internal string Status => _status;

    internal string? RowTransferText(string name) =>
        _rowTransfers.TryGetValue(name, out var transfer)
            ? string.Concat(transfer.Down.Text, "|", transfer.Up.Text)
            : null;

    internal IFilePicker Picker
    {
        get => _picker ??= _host?.Files ?? throw new InvalidOperationException("The view is not attached to a host with a file picker.");
        set => _picker = value;
    }

    public void AttachHost(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        _host = host;
        Publish();
    }

    public void HandleCommand(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (id.StartsWith("editor.", StringComparison.Ordinal))
        {
            _editor?.HandleCommand(id);
            return;
        }

        switch (id)
        {
            case "toggle":
                ToggleSelectedTunnel();
                break;
            case "new":
                CreateRequested?.Invoke();
                break;
            case "refresh":
                RefreshRequested?.Invoke();
                break;
            case "delete":
                _ = ConfirmDeleteAsync();
                break;
            case "paste":
                _ = PasteClipboardProfileAsync();
                break;
            case "import":
                _ = PickImportPathAsync();
                break;
            case "export":
                _ = PickExportPathAsync();
                break;
            default:
                break;
        }
    }

    public void SetReadOnly(bool readOnly)
    {
        _readOnly = readOnly;

        UpdateEmptyState();

        ShowBanner();
        _editor.IsEnabled = !readOnly && !_editorReadOnly;
        _policyView.IsEnabled = !readOnly;
        _displayName.IsEnabled = !readOnly;
        _save.IsEnabled = !readOnly;
        _cancel.IsEnabled = !readOnly;
        _editor.PeersSection.IsEnabled = !readOnly;
        _delete.IsEnabled = !readOnly;
        UpdatePaneHeader();
        Publish();
    }

    public void Publish()
    {
        if (_host is null)
        {
            return;
        }

        var subtitle = _readOnly
            ? ReadOnlyMessage
            : _paneTitle.Length > 0 ? _paneTitle : _status;
        _host.SetSnapshot(new ShellSnapshot(ProductTitle, subtitle, CommandSet.Empty, _busy)
        {
            IsDirty = _dirty,
        });
    }

    public void ShowTunnels(IReadOnlyList<TunnelListItem> tunnels, string? selectedName)
    {
        ArgumentNullException.ThrowIfNull(tunnels);

        _suspendSelection = true;
        try
        {
            _tunnelList.Items.Clear();
            _rowNames.Clear();
            _rowTransfers.Clear();

            foreach (var tunnel in tunnels)
            {
                _rowNames.Add(tunnel.Name);
                _tunnelList.Items.Add(BuildTunnelRow(tunnel));
            }

            var index = selectedName is null ? -1 : _rowNames.IndexOf(selectedName);
            _tunnelList.SelectedIndex = index;
        }
        finally
        {
            _suspendSelection = false;
        }

        _lastTunnels = tunnels;
        _selectedName = selectedName;
        UpdateEmptyState();
        if (selectedName is null && !_editorIsNew)
        {
            _editor.IsVisible = false;
            _displayCard.IsVisible = false;
            _summaryCard.IsVisible = false;
            _policyView.IsVisible = false;
            _actionRow.IsVisible = false;
            _editor.PeersSection.IsVisible = false;
            _pane.IsVisible = false;
            _emptyState.IsVisible = true;
        }

        UpdateSummaryCard();
        UpdatePaneHeader();
        Publish();
    }

    public void ShowTunnelTransfers(IReadOnlyDictionary<string, TransferView> transfers)
    {
        ArgumentNullException.ThrowIfNull(transfers);

        _transfers = transfers;

        foreach (var (name, (down, up)) in _rowTransfers)
        {
            if (transfers.TryGetValue(name, out var transfer))
            {
                down.Text = string.Concat("\u2193 ", transfer.DownloadRate);
                up.Text = string.Concat("\u2191 ", transfer.UploadRate);
            }
        }

        if (!string.Equals(_bandwidthName, _selectedName, StringComparison.Ordinal))
        {
            _bandwidth.Clear();
            _bandwidthName = _selectedName;
        }

        var selectedItem = _selectedName is null
            ? null
            : _lastTunnels.FirstOrDefault(tunnel => string.Equals(tunnel.Name, _selectedName, StringComparison.Ordinal));
        var isUp = string.Equals(selectedItem?.State, "Up", StringComparison.Ordinal);

        if (isUp && _selectedName is not null && transfers.TryGetValue(_selectedName, out var selected))
        {
            _bandwidth.Sample(selected.DownloadBytesPerSecond, selected.UploadBytesPerSecond);
            _bandwidthDown.Text = string.Concat("\u2193 ", selected.DownloadRate);
            _bandwidthUp.Text = string.Concat("\u2191 ", selected.UploadRate);
        }
        else
        {
            _bandwidth.Clear();
            _bandwidthDown.Text = selectedItem is null ? string.Empty : "Not connected";
            _bandwidthUp.Text = string.Empty;
        }

        UpdatePaneHeader();
    }

    public void ShowEditor(EditorSnapshot editor)
    {
        ArgumentNullException.ThrowIfNull(editor);

        _editorIsNew = editor.IsNew;
        if (editor.IsNew)
        {
            _selectedName = null;
            _suspendSelection = true;
            _tunnelList.SelectedIndex = -1;
            _suspendSelection = false;
        }

        _editor.Load(editor);
        _editor.IsVisible = true;
        _editorReadOnly = editor.IsReadOnly;
        _editor.IsEnabled = !editor.IsReadOnly && !_readOnly;
        _pane.IsVisible = true;
        _pane.Offset = default;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_pane.IsVisible)
                {
                    _pane.Offset = default;
                }
            },
            DispatcherPriority.Background);
        _emptyState.IsVisible = false;
        _displayCard.IsVisible = !editor.IsNew;
        _summaryCard.IsVisible = false;
        _policyView.IsVisible = !editor.IsNew;
        _bandwidthCard.IsVisible = !editor.IsNew;
        _documentActions.IsVisible = !editor.IsNew;
        _editorActions.IsVisible = !editor.IsReadOnly;
        _save.IsVisible = !editor.IsReadOnly;
        _cancel.IsVisible = !editor.IsReadOnly;
        _actionRow.IsVisible = true;
        _editor.PeersSection.IsVisible = true;
        MarkDirty(false);
        UpdatePaneHeader();
    }

    public void UpdateEditorKeys(bool hasPrivateKey, string? publicKey) =>
        _editor.UpdateKeys(hasPrivateKey, publicKey);

    public void AppendEditorPeerRow(EditorPeerInput peer) => _editor.AppendPeer(peer);

    public void RemoveEditorPeerRow(int index) => _editor.RemovePeer(index);

    public void HideEditor()
    {
        _editor.IsVisible = false;
        _editorIsNew = false;
        _displayCard.IsVisible = false;
        _policyView.IsVisible = false;
        _documentActions.IsVisible = false;
        _editorActions.IsVisible = false;
        _editor.PeersSection.IsVisible = false;
        _bandwidthCard.IsVisible = _selectedName is not null;
        MarkDirty(false);
        UpdateSummaryCard();

        if (_selectedName is null)
        {
            _pane.IsVisible = false;
            _emptyState.IsVisible = true;
        }

        UpdatePaneHeader();
    }

    public void ShowRename(TunnelRenameSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _displayName.Text = snapshot.CurrentDisplayName;
        _displayCard.IsVisible = !_editorIsNew;
    }

    public void HideRename()
    {
    }

    public void ShowPolicy(TunnelPolicySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _policyView.Load(snapshot);
        _policyView.SetDnsLocked(snapshot.IsDnsLocked);
        _policyView.IsVisible = !_editorIsNew;
    }

    public void HidePolicy()
    {
        _policyView.IsVisible = false;
    }

    internal List<string> EditorErrors { get; } = [];

    public void SetEditorError(string fieldKey, string message)
    {
        EditorErrors.Add($"{fieldKey}|{message}");
        _editor?.SetEditorError(fieldKey, message);
    }

    public void SetStatus(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        _status = message;
        Publish();
    }

    public void ShowToast(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        _host?.Notifications.Toast(message, MessageSeverity.Success);
    }

    public void SetError(string? message)
    {
        _error = string.IsNullOrEmpty(message) ? null : message;
        ShowBanner();
    }

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        SetError(error.Message);
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        BusyChanged?.Invoke(busy);
        Publish();
    }

    public void RestoreSelection(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var index = _rowNames.IndexOf(name);
        if (index < 0)
        {
            return;
        }

        _suspendSelection = true;
        _tunnelList.SelectedIndex = index;
        _suspendSelection = false;
        _selectedName = name;
        UpdatePaneHeader();
    }

    public bool IsDirty => _dirty;

    public async Task<SavePromptChoice> ConfirmSaveAsync(string tunnelName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tunnelName);

        if (_host is null)
        {
            return SavePromptChoice.Discard;
        }

        var choice = await _host.Dialogs.ConfirmSaveAsync(tunnelName, cancellationToken).ConfigureAwait(true);
        if (choice == SavePromptChoice.Save)
        {
            _editor?.HandleCommand("editor.save");
        }

        return choice;
    }

    public async Task<bool> ConfirmCloseAsync(IReadOnlyList<string> connectedNames, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connectedNames);

        var host = _host;
        if (host is null)
        {
            return false;
        }

        var result = await host.Dialogs.ConfirmAsync(
            new ConfirmRequest(
                "Disconnect the VPN and quit?",
                $"Closing VPN Manager will disconnect: {string.Join(", ", connectedNames)}.",
                "Disconnect and quit"),
            cancellationToken).ConfigureAwait(true);

        return result == ConfirmResult.Accept;
    }

    public void ShowWindow() => _host?.ShowWindow();

    public async Task<ImportChoice?> ConfirmImportAsync(ImportDefaults defaults, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(defaults);

        var host = _host;
        if (host is null)
        {
            return null;
        }

        var label = "Interface name: letters, digits, _ = + . -, 15 characters at most, no '..'.";
        var tunnelName = defaults.TunnelName;
        while (true)
        {
            var entered = await host.Prompts.PromptAsync(
                new PromptRequest(
                    "Import a tunnel",
                    label,
                    tunnelName,
                    "Continue"),
                cancellationToken).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(entered))
            {
                return null;
            }

            tunnelName = entered.Trim();
            if (TunnelNameRules.IsValid(tunnelName) && TunnelNameRules.IsConfined(tunnelName))
            {
                break;
            }

            label = $"'{tunnelName}' is not a usable interface name. Letters, digits, _ = + . -, 15 characters at most, no '..'.";
        }

        var displayName = await host.Prompts.PromptAsync(
            new PromptRequest(
                "Import a tunnel",
                "Display name, the NetworkManager connection id:",
                defaults.DisplayName,
                "Continue"),
            cancellationToken).ConfigureAwait(true);
        if (displayName is null)
        {
            return null;
        }

        var removal = await host.Dialogs.ConfirmAsync(
            new ConfirmRequest(
                "Remove the imported file?",
                $"'{Path.GetFileName(defaults.SourcePath)}' is copied into the tunnel store when the import succeeds. Removing the source leaves one copy on disk, the stored one.",
                "Remove the file",
                CancelLabel: "Keep it"),
            cancellationToken).ConfigureAwait(true);

        return new ImportChoice(tunnelName.Trim(), displayName.Trim(), removal == ConfirmResult.Accept);
    }

    public void ShowDnsLeakWarning(string? message)
    {
        _notice = message;
        ShowBanner();
    }

    private void ShowBanner()
    {
        if (_host is null)
        {
            return;
        }

        if (_readOnly)
        {
            _host.Notifications.Banner(ReadOnlyMessage, MessageSeverity.Warning);
            return;
        }

        if (_error is { } error)
        {
            _host.Notifications.Banner(error, MessageSeverity.Error);
            return;
        }

        if (_notice is { } notice)
        {
            _host.Notifications.Banner(notice, MessageSeverity.Warning);
            return;
        }

        _host.Notifications.DismissBanner();
    }

    public async Task<bool> ConfirmDnsLeakAsync(string message, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var host = _host;
        if (host is null)
        {
            return false;
        }

        var result = await host.Dialogs.ConfirmAsync(
            new ConfirmRequest(
                "Apply a DNS mode that can leak?",
                message,
                "Apply anyway",
                CancelLabel: "Cancel"),
            cancellationToken).ConfigureAwait(true);

        return result == ConfirmResult.Accept;
    }

    private static Button IconButton(string iconKey, string name)
    {
        var button = new Button { Classes = { "tool" } };

        if (Application.Current?.TryFindResource(iconKey, out var value) == true && value is Geometry geometry)
        {
            var glyph = new global::Avalonia.Controls.Shapes.Path { Data = geometry };
            glyph.Classes.Add("icon");
            button.Content = glyph;
        }
        else
        {
            button.Content = name;
            button.Classes.Add("text");
        }

        ToolTip.SetTip(button, name);
        AutomationProperties.SetName(button, name);
        return button;
    }

    private void UpdateColumns(double width)
    {
        var wide = width >= 720;
        if (wide == _wideLayout)
        {
            return;
        }

        _wideLayout = wide;
        ApplyColumns(wide);
    }

    private void ApplyColumns(bool wide)
    {
        if (wide)
        {
            _columns.ColumnDefinitions = new ColumnDefinitions("6*,5*");
            _columns.RowDefinitions = new RowDefinitions("Auto");
            _columns.ColumnSpacing = 24;
            _columns.RowSpacing = 0;
            Grid.SetColumn(_rightColumn, 1);
            Grid.SetRow(_rightColumn, 0);
            return;
        }

        _columns.ColumnDefinitions = new ColumnDefinitions("1*");
        _columns.RowDefinitions = new RowDefinitions("Auto,Auto");
        _columns.ColumnSpacing = 0;
        _columns.RowSpacing = 16;
        Grid.SetColumn(_rightColumn, 0);
        Grid.SetRow(_rightColumn, 1);
    }

    private static MessageSeverity SeverityFor(string state) => state switch
    {
        "Up" => MessageSeverity.Success,
        "Unknown" => MessageSeverity.Warning,
        _ => MessageSeverity.Information,
    };

    private Grid BuildTunnelRow(TunnelListItem tunnel)
    {
        var name = new TextBlock
        {
            Text = tunnel.ShownName,
            Classes = { "heading" },
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = new StatusChip();
        chip.Show(tunnel.State, SeverityFor(tunnel.State));

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(name, 0);
        Grid.SetColumn(chip, 1);
        top.Children.Add(name);
        top.Children.Add(chip);

        var detail = new TextBlock
        {
            Text = string.Concat(tunnel.Configuration, " \u00b7 ", tunnel.Peers),
            Classes = { "muted" },
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var hasTransfer = _transfers.TryGetValue(tunnel.Name, out var transfer);
        var down = new TextBlock
        {
            Text = string.Concat("\u2193 ", hasTransfer ? transfer!.DownloadRate : "0 B/s"),
            Classes = { "muted" },
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var up = new TextBlock
        {
            Text = string.Concat("\u2191 ", hasTransfer ? transfer!.UploadRate : "0 B/s"),
            Classes = { "muted" },
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _rowTransfers[tunnel.Name] = (down, up);

        var rates = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        Grid.SetColumn(down, 0);
        Grid.SetColumn(up, 1);
        rates.Children.Add(down);
        rates.Children.Add(up);

        var stack = new StackPanel { Spacing = 4, Children = { top, detail } };
        if (tunnel.Note is not null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = tunnel.Note,
                Classes = { tunnel.Source == TunnelSource.NetworkManager ? "muted" : "error" },
                TextWrapping = TextWrapping.Wrap,
            });
        }

        stack.Children.Add(rates);

        var row = new Grid { Children = { stack } };
        AutomationProperties.SetName(row, string.Concat(tunnel.ShownName, ", ", tunnel.State));
        return row;
    }

    private void OnTunnelSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            HandleSelectionChange();
        }
        catch (Exception exception)
        {
            SetError(exception.Message);
        }
    }

    private void HandleSelectionChange()
    {
        if (_suspendSelection)
        {
            return;
        }

        var newName = CurrentSelection();
        if (string.Equals(newName, _selectedName, StringComparison.Ordinal))
        {
            UpdatePaneHeader();
            return;
        }

        _selectedName = newName;
        if (newName is null)
        {
            HideEditor();
            return;
        }

        TunnelSelected?.Invoke(newName);
        UpdatePaneHeader();
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        e.DragEffects = files is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var paths = e.DataTransfer.TryGetFiles()?
            .Select(item => item.TryGetLocalPath())
            .Where(path => path is not null)
            .Select(path => path!)
            .ToArray() ?? [];

        HandleDrop(paths);
    }

    internal void HandleDrop(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        foreach (var path in paths)
        {
            ImportRequested?.Invoke(path);
        }
    }

    private void UpdateSummaryCard()
    {
        var item = _selectedName is null
            ? null
            : _lastTunnels.FirstOrDefault(tunnel => string.Equals(tunnel.Name, _selectedName, StringComparison.Ordinal));

        if (item is null || item.Source != TunnelSource.NetworkManager)
        {
            _summaryCard.IsVisible = false;
            return;
        }

        _summaryState.Show(item.State, SeverityFor(item.State));
        _summaryPeers.Text = item.Peers;
        _summarySource.Text = item.Configuration;
        _summaryCard.IsVisible = true;
    }

    private void UpdateEmptyState()
    {
        if (_lastTunnels.Count == 0)
        {
            _emptyState.Configure(EmptyHeading, EmptyDetail, _readOnly ? string.Empty : EmptyAction);
        }
        else
        {
            _emptyState.Configure(SelectHeading, SelectDetail);
        }
    }

    private void UpdatePaneHeader()
    {
        var item = _selectedName is null || _editorIsNew
            ? null
            : _lastTunnels.FirstOrDefault(tunnel => string.Equals(tunnel.Name, _selectedName, StringComparison.Ordinal));
        var hasSelection = item is not null;
        var up = string.Equals(item?.State, "Up", StringComparison.Ordinal);

        _paneTitle = _editorIsNew ? "New tunnel" : item?.ShownName ?? string.Empty;
        _connect.Content = up ? "Disconnect" : "Connect";
        _connect.IsVisible = hasSelection;
        _connect.IsEnabled = hasSelection && !_readOnly && !_busy;

        var visible = hasSelection || _editorIsNew;
        _pane.IsVisible = visible;
        _emptyState.IsVisible = !visible;
        _actionRow.IsVisible = visible;
        Publish();
    }

    private void MarkDirty(bool dirty)
    {
        if (_dirty == dirty)
        {
            return;
        }

        _dirty = dirty;
        Publish();
    }

    private void CommitDisplayName()
    {
        if (_selectedName is null || _editorIsNew)
        {
            return;
        }

        RenameSubmitted?.Invoke(new TunnelRenameInput(_selectedName, _displayName.Text ?? string.Empty));
    }


    private void ToggleSelectedTunnel()
    {
        if (CurrentSelection() is { } name)
        {
            ToggleRequested?.Invoke(name);
            return;
        }

        SetError("Select a tunnel first.");
    }

    private string? CurrentSelection()
    {
        var index = _tunnelList.SelectedIndex;
        return index >= 0 && index < _rowNames.Count ? _rowNames[index] : null;
    }

    private void WithSelection(Action<string> action)
    {
        if (CurrentSelection() is { } name)
        {
            action(name);
            return;
        }

        SetError("Select a tunnel first.");
    }

    private async Task ConfirmDeleteAsync()
    {
        if (CurrentSelection() is not { } name)
        {
            SetError("Select a tunnel first.");
            return;
        }

        var host = _host;
        if (host is null)
        {
            return;
        }

        var answer = await host.Dialogs.ConfirmAsync(
            new ConfirmRequest(
                $"Delete '{name}'?",
                "This removes the tunnel configuration from disk. Stop a running tunnel first; the application refuses to delete one that is up.",
                "Delete",
                Destructive: true)).ConfigureAwait(true);

        if (answer == ConfirmResult.Accept)
        {
            DeleteRequested?.Invoke(name);
        }
    }

    private async Task PasteClipboardProfileAsync()
    {
        try
        {
            var text = await ReadClipboardTextAsync().ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(text))
            {
                SetError("The clipboard holds no text to paste as a profile.");
                return;
            }

            ProfileTextPasted?.Invoke(text);
        }
        catch (Exception exception)
        {
            SetError(exception.Message);
        }
    }

    private async Task PickImportPathAsync()
    {
        try
        {
            if (await PickOpenAsync("Import a WireGuard configuration").ConfigureAwait(true) is { } path)
            {
                ImportRequested?.Invoke(path);
            }
        }
        catch (Exception exception)
        {
            SetError(exception.Message);
        }
    }

    private async Task<string?> PickOpenAsync(string title)
    {
        var files = await Picker.OpenFilesAsync(new FilePickerOptions(title, false, [])).ConfigureAwait(true);
        return files.Count > 0 ? files[0] : null;
    }

    private async Task<string?> PickSaveAsync(string title, string suggestedFileName)
    {
        return await Picker.SaveFileAsync(new SaveFilePickerOptions(title, suggestedFileName, [])).ConfigureAwait(true);
    }

    private async Task<string?> ReadClipboardTextAsync() =>
        _host is null ? null : await _host.Clipboard.GetTextAsync().ConfigureAwait(true);

    private async Task PickExportPathAsync()
    {
        if (CurrentSelection() is not { } name)
        {
            SetError("Select a tunnel before exporting.");
            return;
        }

        try
        {
            if (await PickSaveAsync("Export the WireGuard configuration", string.Concat(name, ".conf")).ConfigureAwait(true) is { } path)
            {
                ExportRequested?.Invoke(path);
            }
        }
        catch (Exception exception)
        {
            SetError(exception.Message);
        }
    }
}
