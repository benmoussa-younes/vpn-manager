using Core.Mvp.Services;
using Core.Mvp.Views;

namespace VpnManager.Core.Presentation;

public interface ITunnelListView : IView
{
    event Action RefreshRequested;

    event Action<string> TunnelSelected;

    event Action CreateRequested;

    event Action<string> DeleteRequested;

    event Action<TunnelRenameInput> RenameSubmitted;

    event Action<TunnelPolicyInput> PolicySubmitted;

    event Action<string> ToggleRequested;

    event Action<string> ImportRequested;

    event Action<string> ProfileTextPasted;

    event Action<string> ExportRequested;

    event Action<EditorInput> SaveRequested;

    event Action EditorCancelRequested;

    event Action EditorPeerAddRequested;

    event Action<int> EditorPeerRemoveRequested;

    event Action EditorKeyPairRequested;

    event Action<string> StateBackupRequested;

    event Action<string> StateRestoreRequested;

    void ShowTunnels(IReadOnlyList<TunnelListItem> tunnels, string? selectedName);

    void ShowTunnelTransfers(IReadOnlyDictionary<string, TransferView> transfers);

    void ShowEditor(EditorSnapshot editor);

    void ShowRename(TunnelRenameSnapshot snapshot);

    void HideRename();

    void UpdateEditorKeys(bool hasPrivateKey, string? publicKey);

    void AppendEditorPeerRow(EditorPeerInput peer);

    void RemoveEditorPeerRow(int index);

    void HideEditor();

    void SetEditorError(string fieldKey, string message);

    void SetStatus(string message);

    void ShowToast(string message);

    void SetError(string? message);

    void ShowPolicy(TunnelPolicySnapshot snapshot);

    void HidePolicy();

    Task<bool> ConfirmCloseAsync(IReadOnlyList<string> connectedNames, CancellationToken cancellationToken = default);

    Task<ImportChoice?> ConfirmImportAsync(ImportDefaults defaults, CancellationToken cancellationToken = default);

    void ShowDnsLeakWarning(string? message);

    Task<bool> ConfirmDnsLeakAsync(string message, CancellationToken cancellationToken = default);

    void ShowWindow();

    void RestoreSelection(string name);

    bool IsDirty { get; }

    Task<SavePromptChoice> ConfirmSaveAsync(string tunnelName, CancellationToken cancellationToken = default);
}
