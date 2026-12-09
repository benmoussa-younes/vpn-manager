using Core.Mvp.Services;
using Core.Results;
using VpnManager.Core.Presentation;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeTunnelView : ITunnelListView
{
    internal List<string> Strings { get; } = [];

    internal bool ThrowOnShowTunnels { get; set; }

    internal IReadOnlyList<TunnelListItem> Tunnels { get; private set; } = [];

    internal int ShowTunnelsCount { get; private set; }

    internal string? SelectedName { get; private set; }

    internal EditorSnapshot? Editor { get; private set; }

    internal bool EditorVisible { get; private set; }

    internal List<string> EditorErrors { get; } = [];

    internal string? Status { get; private set; }

    internal List<string> Toasts { get; } = [];

    internal string? Error { get; private set; }

    internal bool Busy { get; private set; }

    internal List<EditorPeerInput> AppendedPeers { get; } = [];

    internal List<int> RemovedPeerIndexes { get; } = [];

    internal List<(bool HasPrivateKey, string? PublicKey)> KeyUpdates { get; } = [];


    internal TunnelPolicySnapshot? Policy { get; private set; }

    internal bool PolicyVisible { get; private set; }

    public void ShowPolicy(TunnelPolicySnapshot snapshot)
    {
        Policy = snapshot;
        PolicyVisible = true;
    }

    public void HidePolicy() => PolicyVisible = false;


    internal List<IReadOnlyList<string>> CloseConfirmations { get; } = [];

    internal bool CloseAnswer { get; set; } = true;

    public Task<bool> ConfirmCloseAsync(IReadOnlyList<string> connectedNames, CancellationToken cancellationToken = default)
    {
        CloseConfirmations.Add(connectedNames);
        return Task.FromResult(CloseAnswer);
    }

    internal ImportDefaults? ImportDefaults { get; private set; }

    internal ImportChoice? ImportAnswer { get; set; }

    internal bool CancelImport { get; set; }

    public Task<ImportChoice?> ConfirmImportAsync(ImportDefaults defaults, CancellationToken cancellationToken = default)
    {
        ImportDefaults = defaults;
        return Task.FromResult(CancelImport
            ? null
            : ImportAnswer ?? new ImportChoice(defaults.TunnelName, defaults.DisplayName, false));
    }

    internal List<string?> DnsLeakWarnings { get; } = [];

    internal bool DnsLeakAnswer { get; set; } = true;

    internal int DnsLeakConfirms { get; private set; }

    public void ShowDnsLeakWarning(string? message) => DnsLeakWarnings.Add(message);

    public Task<bool> ConfirmDnsLeakAsync(string message, CancellationToken cancellationToken = default)
    {
        DnsLeakConfirms++;
        return Task.FromResult(DnsLeakAnswer);
    }


    internal bool WindowShown { get; private set; }

    public void ShowWindow() => WindowShown = true;

    public event Action? RefreshRequested;

    public event Action<TunnelPolicyInput>? PolicySubmitted;

    internal void RaisePolicySubmitted(TunnelPolicyInput input) => PolicySubmitted?.Invoke(input);

    public event Action<string>? TunnelSelected;

    public event Action? CreateRequested;

    public event Action<string>? DeleteRequested;

    public event Action<TunnelRenameInput>? RenameSubmitted;

    public event Action<string>? ToggleRequested;

    public event Action<string>? ImportRequested;

    public event Action<string>? ProfileTextPasted;

    public event Action<string>? ExportRequested;

    public event Action<EditorInput>? SaveRequested;

    public event Action? EditorCancelRequested;

    public event Action? EditorPeerAddRequested;

    public event Action<int>? EditorPeerRemoveRequested;

    public event Action? EditorKeyPairRequested;

    public event Action<string>? StateBackupRequested;

    public event Action<string>? StateRestoreRequested;

    internal void RequestRefresh() => RefreshRequested?.Invoke();

    internal void SelectTunnel(string name) => TunnelSelected?.Invoke(name);

    internal void RequestCreate() => CreateRequested?.Invoke();

    internal void RequestDelete(string name) => DeleteRequested?.Invoke(name);

    internal List<string> RenameRequests { get; } = [];

    internal List<TunnelRenameInput> RenameSubmissions { get; } = [];

    internal TunnelRenameSnapshot? Rename { get; private set; }

    internal bool RenameVisible { get; private set; }

    internal void SubmitRename(TunnelRenameInput input)
    {
        RenameSubmissions.Add(input);
        RenameSubmitted?.Invoke(input);
    }

    internal void RequestToggle(string name) => ToggleRequested?.Invoke(name);

    internal void RequestImport(string path) => ImportRequested?.Invoke(path);

    internal void RequestPasteProfile(string text) => ProfileTextPasted?.Invoke(text);

    internal void RequestExport(string path) => ExportRequested?.Invoke(path);

    internal void RequestStateBackup(string path) => StateBackupRequested?.Invoke(path);

    internal void RequestStateRestore(string path) => StateRestoreRequested?.Invoke(path);

    internal void RequestSave(EditorInput input) => SaveRequested?.Invoke(input);

    internal void RequestCancel() => EditorCancelRequested?.Invoke();

    internal void RequestAddPeer() => EditorPeerAddRequested?.Invoke();

    internal void RequestRemovePeer(int index) => EditorPeerRemoveRequested?.Invoke(index);

    internal void RequestKeyPair() => EditorKeyPairRequested?.Invoke();

    internal bool ReceivedTextContaining(string text) =>
        Strings.Any(value => value.Contains(text, StringComparison.Ordinal));

    public void ShowTunnels(IReadOnlyList<TunnelListItem> tunnels, string? selectedName)
    {
        if (ThrowOnShowTunnels)
        {
            throw new InvalidOperationException("the view refused the rows");
        }

        ShowTunnelsCount++;
        Tunnels = tunnels;
        SelectedName = selectedName;

        foreach (var tunnel in tunnels)
        {
            Strings.Add(tunnel.Name);
            Strings.Add(tunnel.State);
            Strings.Add(tunnel.Peers);
            Strings.Add(tunnel.Configuration);

            if (tunnel.Note is not null)
            {
                Strings.Add(tunnel.Note);
            }
        }
    }

    public void ShowTunnelTransfers(IReadOnlyDictionary<string, TransferView> transfers) => TunnelTransfers = transfers;

    internal IReadOnlyDictionary<string, TransferView> TunnelTransfers { get; private set; } =
        new Dictionary<string, TransferView>(StringComparer.Ordinal);

    public void ShowEditor(EditorSnapshot editor)
    {
        Editor = editor;
        EditorVisible = true;
        Strings.Add(editor.Title);
        Strings.Add(editor.Name);
        Strings.Add(editor.Addresses);
        Strings.Add(editor.Dns);
        Strings.Add(editor.ListenPort);
        Strings.Add(editor.Mtu);
        Strings.Add(editor.Table);

        if (editor.PublicKey is not null)
        {
            Strings.Add(editor.PublicKey);
        }

        foreach (var peer in editor.Peers)
        {
            RecordPeer(peer);
        }
    }

    public void UpdateEditorKeys(bool hasPrivateKey, string? publicKey)
    {
        KeyUpdates.Add((hasPrivateKey, publicKey));

        if (publicKey is not null)
        {
            Strings.Add(publicKey);
        }
    }

    public void AppendEditorPeerRow(EditorPeerInput peer)
    {
        AppendedPeers.Add(peer);
        RecordPeer(peer);
    }

    public void RemoveEditorPeerRow(int index) => RemovedPeerIndexes.Add(index);

    public void HideEditor() => EditorVisible = false;

    public void ShowRename(TunnelRenameSnapshot snapshot)
    {
        Rename = snapshot;
        RenameVisible = true;
        Strings.Add(snapshot.Name);
        Strings.Add(snapshot.CurrentDisplayName);
    }

    public void HideRename() => RenameVisible = false;

    public void SetEditorError(string fieldKey, string message) => EditorErrors.Add($"{fieldKey}|{message}");

    public void SetStatus(string message) => Status = message;

    public void ShowToast(string message) => Toasts.Add(message);

    public void SetError(string? message) => Error = message;

    public void ShowError(CoreError error) => Error = error.Message;

    public void SetBusy(bool busy) => Busy = busy;

    public bool IsDirty { get; set; }

    internal string? RestoredSelection { get; private set; }

    public void RestoreSelection(string name) => RestoredSelection = name;

    internal SavePromptChoice SavePromptAnswer { get; set; } = SavePromptChoice.Discard;

    public Task<SavePromptChoice> ConfirmSaveAsync(string tunnelName, CancellationToken cancellationToken = default)
    {
        if (SavePromptAnswer == SavePromptChoice.Save && Editor is { } editor)
        {
            SaveRequested?.Invoke(new EditorInput(
                editor.Name,
                string.Empty,
                editor.Addresses,
                editor.Dns,
                editor.ListenPort,
                editor.Mtu,
                editor.Table,
                editor.RoutingMode,
                editor.Peers));
        }

        return Task.FromResult(SavePromptAnswer);
    }

    private void RecordPeer(EditorPeerInput peer)
    {
        Strings.Add(peer.Label);
        Strings.Add(peer.PublicKey);
        Strings.Add(peer.PresharedKey);
        Strings.Add(peer.AllowedIps);
        Strings.Add(peer.Endpoint);
        Strings.Add(peer.PersistentKeepalive);
    }
}
