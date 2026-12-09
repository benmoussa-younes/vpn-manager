using System.Globalization;
using Core.Diagnostics;
using Core.Mvp.Presenters;
using Core.Mvp.Services;
using Core.Primitives;
using Core.Results;
using VpnManager.Core.Configuration;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Notifications;
using VpnManager.Core.Runtime;
using VpnManager.Core.Services;
using VpnManager.Core.Validation;
using VpnManager.Core.State;
using ProductOperationJournal = VpnManager.Core.State.IOperationJournal;

namespace VpnManager.Core.Presentation;

public sealed class TunnelListPresenter : PresenterBase<ITunnelListView>
{
    private static readonly TransferView ZeroTransfer = new("0 B/s", "0 B", "0 B/s", "0 B");

    private readonly TimeProvider _timeProvider;
    private readonly IRoutingPrerequisiteReader? _routingPrerequisite;
    private TunnelService _service;
    private ProductOperationJournal? _journal;
    private INotifier? _notifier;
    private INetworkCounterReader? _counterReader;
    private EditorSession? _editor;
    private string? _selectedName;
    private IReadOnlyList<TunnelSummary>? _lastSummaries;
    private int _operationsInFlight;
    private readonly Dictionary<string, TransferSample> _transferSamples = new(StringComparer.Ordinal);
    private IConnectivityReader? _connectivity;
    private NetworkConnectivity _lastConnectivity = NetworkConnectivity.Unknown;
    private bool _connectivityKnown;
    private readonly IApplicationLogger? _logger;
    private readonly IApplicationStateStore? _stateStore;

    public TunnelListPresenter(
        ITunnelListView view,
        TunnelService service,
        TimeProvider? timeProvider = null,
        INetworkCounterReader? counterReader = null,
        IRoutingPrerequisiteReader? routingPrerequisite = null,
        INotifier? notifier = null,
        ProductOperationJournal? journal = null,
        IConnectivityReader? connectivity = null,
        IApplicationLogger? logger = null,
        IApplicationStateStore? stateStore = null)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(service);

        _service = service;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _counterReader = counterReader;
        _routingPrerequisite = routingPrerequisite;
        _notifier = notifier;
        _connectivity = connectivity;
        _journal = journal;
        _logger = logger;
        _stateStore = stateStore;

        view.RefreshRequested += () => RunGuarded(RefreshAsync);
        view.TunnelSelected += name => RunGuarded(() => SelectAsync(name));
        view.CreateRequested += () => RunGuarded(BeginCreateAsync);
        view.DeleteRequested += name => RunGuarded(() => DeleteAsync(name));
        view.ToggleRequested += name => RunGuarded(() => ToggleAsync(name));
        view.ImportRequested += path => RunGuarded(() => ImportAsync(path));
        view.ProfileTextPasted += text => RunGuarded(() => BeginCreateFromTextAsync(text));
        view.ExportRequested += path => RunGuarded(() => ExportAsync(path));
        view.SaveRequested += input => RunGuarded(() => SaveAsync(input));
        view.EditorCancelRequested += CancelEditor;
        view.EditorPeerAddRequested += AddPeer;
        view.EditorPeerRemoveRequested += RemovePeer;
        view.EditorKeyPairRequested += () => RunGuarded(GenerateKeyPairAsync);
        view.RenameSubmitted += input => RunGuarded(() => RenameAsync(input));
        view.PolicySubmitted += input => RunGuarded(() => ApplyPolicyAsync(input));
        view.StateBackupRequested += BackupState;
        view.StateRestoreRequested += path => RunGuarded(() => RestoreStateAsync(path));
    }

    public string? SelectedTunnel => _selectedName;

    public Task? PendingOperation { get; private set; }

    private void Journal(string operation, string message) => _ = _journal?.Record(operation, message);

    private void BackupState(string path)
    {
        if (_stateStore is null)
        {
            return;
        }

        var exported = _stateStore.Export(path);
        if (!exported.IsSuccess)
        {
            ShowExpectedError(exported.Error, "backup");
            return;
        }

        Journal("state.backup", "state backed up");
        View.ShowToast("State backed up.");
    }

    private async Task RestoreStateAsync(string path)
    {
        if (_stateStore is null)
        {
            return;
        }

        var loaded = _stateStore.LoadFrom(path);
        if (!loaded.TryGetValue(out var state))
        {
            ShowExpectedError(loaded.Error, "restore");
            return;
        }

        var saved = _stateStore.Save(state);
        if (!saved.IsSuccess)
        {
            ShowExpectedError(saved.Error, "restore");
            return;
        }

        Journal("state.restore", "state restored");
        View.ShowToast("State restored.");
        await RefreshAsync().ConfigureAwait(true);
    }

    private void ShowExpectedError(CoreError error, string operation)
    {
        _logger?.Log(LogLevel.Warning, $"tunnel.{operation} failed: {error.Code}: {error.Message}");
        Journal($"tunnel.{operation}", $"failed: {error.Code}");
        View.SetError(error.Message);
    }

    private void ShowExpectedError(string message, string operation)
    {
        _logger?.Log(LogLevel.Warning, $"tunnel.{operation} refused");
        Journal($"tunnel.{operation}", "refused");
        View.SetError(message);
    }

    private void ShowEditorError(string fieldKey, CoreError error, string operation)
    {
        _logger?.Log(LogLevel.Warning, $"tunnel.{operation} failed: {error.Code}: {error.Message}");
        Journal($"tunnel.{operation}", $"failed: {error.Code}");
        View.SetEditorError(fieldKey, error.Message);
    }

    protected override ValueTask OnInitializeAsync(CancellationToken cancellationToken) =>
        new(RefreshCoreAsync(reconcile: false));

    public async Task RefreshAsync() => await RefreshCoreAsync(reconcile: true).ConfigureAwait(true);

    private async Task RefreshCoreAsync(bool reconcile)
    {
        SetBusy(true);
        View.SetError(null);

        try
        {
            var tunnels = await Task.Run(() => _service.ListTunnelsAsync(reconcile)).ConfigureAwait(true);
            if (!tunnels.TryGetValue(out var summaries))
            {
                ShowExpectedError(tunnels.Error, "refresh");
                return;
            }

            ApplySummaries(summaries);
        }
        finally
        {
            SetBusy(false);
        }
    }

    public async Task<bool> PollStateAsync()
    {
        if (_operationsInFlight > 0)
        {
            return false;
        }

        var tunnels = await Task.Run(() => _service.ListTunnelsAsync()).ConfigureAwait(true);
        if (!tunnels.TryGetValue(out var summaries))
        {
            return false;
        }

        await CheckConnectivityAsync(CancellationToken.None).ConfigureAwait(true);

        if (_lastSummaries is not null && _lastSummaries.SequenceEqual(summaries))
        {
            return false;
        }

        ApplySummaries(summaries);
        return true;
    }

    private void ApplySummaries(IReadOnlyList<TunnelSummary> summaries)
    {
        var previous = _lastSummaries;
        _lastSummaries = summaries;

        if (previous is not null && _operationsInFlight == 0)
        {
            NotifyTransitions(previous, summaries);
        }

        if (_selectedName is not null && !summaries.Any(summary => string.Equals(summary.Name, _selectedName, StringComparison.Ordinal)))
        {
            _selectedName = null;
        }

        View.ShowTunnels(summaries.Select(ToListItem).ToArray(), _selectedName);
        View.SetStatus(summaries.Count == 1 ? "1 tunnel." : $"{summaries.Count} tunnels.");
    }

    public async Task ToggleAsync(string name)
    {
        var row = _lastSummaries?
            .FirstOrDefault(summary => string.Equals(summary.Name, name, StringComparison.Ordinal));
        if (row is null)
        {
            return;
        }

        if (row.State == TunnelState.Up)
        {
            await StopAsync(name).ConfigureAwait(true);
            return;
        }

        await StartAsync(name).ConfigureAwait(true);
    }

    public async Task SelectAsync(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var previous = _selectedName;
        if (View.IsDirty && previous is not null && !string.Equals(previous, name, StringComparison.Ordinal))
        {
            var choice = await View.ConfirmSaveAsync(previous).ConfigureAwait(true);
            if (choice != SavePromptChoice.Discard)
            {
                RestoreSelection(previous);
                return;
            }
        }

        _selectedName = name;
        var summary = _lastSummaries?.FirstOrDefault(row => string.Equals(row.Name, name, StringComparison.Ordinal));
        if (summary is null || summary.Source == TunnelSource.NetworkManager)
        {
            View.HideEditor();
            View.HideRename();
            View.HidePolicy();
            View.ShowDnsLeakWarning(null);
            return;
        }

        var loaded = await BeginEditAsync(name).ConfigureAwait(true);
        if (!loaded.TryGetValue(out var configuration))
        {
            View.ShowDnsLeakWarning(null);
            return;
        }

        var policy = _service.GetPolicy(name, configuration);
        var mode = RoutingModeConvergence.Detect(configuration);
        View.ShowDnsLeakWarning(DnsLeakDetector.Detect(mode, policy.DnsMode)?.Message);
        View.ShowRename(new TunnelRenameSnapshot(name, summary.DisplayName ?? name));
        View.ShowPolicy(new TunnelPolicySnapshot(name, policy.AutoReconnect, policy.DnsMode, policy.SearchDomains));
    }

    public void PollTransfer()
    {
        var transfers = new Dictionary<string, TransferView>(StringComparer.Ordinal);

        if (_counterReader is not null)
        {
            var now = _timeProvider.GetUtcNow();

            foreach (var name in TunnelNames())
            {
                var counters = _counterReader.Read(_service.ResolveInterfaceName(name));
                if (!counters.TryGetValue(out var sample))
                {
                    _transferSamples.Remove(name);
                    transfers[name] = ZeroTransfer;
                    continue;
                }

                var (download, upload) = Rates(name, sample, now);
                transfers[name] = new TransferView(
                    string.Concat(FormatBytes(download), "/s"),
                    FormatBytes(sample.ReceivedBytes),
                    string.Concat(FormatBytes(upload), "/s"),
                    FormatBytes(sample.SentBytes),
                    download,
                    upload);
            }
        }

        View.ShowTunnelTransfers(transfers);
    }

    private IEnumerable<string> TunnelNames()
    {
        if (_selectedName is not null)
        {
            yield return _selectedName;
        }

        if (_lastSummaries is null)
        {
            yield break;
        }

        foreach (var summary in _lastSummaries)
        {
            if (!string.Equals(summary.Name, _selectedName, StringComparison.Ordinal))
            {
                yield return summary.Name;
            }
        }
    }

    private (long Download, long Upload) Rates(string name, NetworkCounters sample, DateTimeOffset now)
    {
        if (!_transferSamples.TryGetValue(name, out var previous))
        {
            _transferSamples[name] = new TransferSample(sample.ReceivedBytes, sample.SentBytes, now);
            return (0, 0);
        }

        var seconds = (now - previous.At).TotalSeconds;
        var download = seconds > 0 ? (long)Math.Max(0, (sample.ReceivedBytes - previous.Received) / seconds) : 0;
        var upload = seconds > 0 ? (long)Math.Max(0, (sample.SentBytes - previous.Sent) / seconds) : 0;

        _transferSamples[name] = new TransferSample(sample.ReceivedBytes, sample.SentBytes, now);
        return (download, upload);
    }

    private static string FormatBytes(long bytes) => ByteSize.FromBytes(bytes).ToHumanString();

    private readonly record struct TransferSample(long Received, long Sent, DateTimeOffset At);

    private async Task BeginCreateAsync()
    {
        if (View.IsDirty && _selectedName is not null)
        {
            var choice = await View.ConfirmSaveAsync(_selectedName).ConfigureAwait(true);
            if (choice != SavePromptChoice.Discard)
            {
                return;
            }
        }

        BeginCreate();
    }

    private void RestoreSelection(string name) => View.RestoreSelection(name);

    public void BeginCreate()
    {
        _editor = new EditorSession { IsNew = true, Name = string.Empty };
        _selectedName = null;
        View.SetError(null);
        View.HideRename();
        View.HidePolicy();
        View.ShowEditor(CreateSnapshot(_editor));
        View.SetStatus("New tunnel: fill in the fields and save.");
    }

    public async Task<Result<TunnelConfiguration>> BeginEditAsync(string name)
    {
        var loaded = await Task.Run(() => _service.LoadConfiguration(name)).ConfigureAwait(true);
        if (!loaded.TryGetValue(out var configuration))
        {
            ShowExpectedError(loaded.Error, "select");
            return loaded;
        }

        var session = new EditorSession
        {
            IsNew = false,
            Name = configuration.Name,
            PendingPrivateKey = configuration.Interface.PrivateKey,
            Addresses = string.Join('\n', configuration.Interface.Addresses),
            Dns = string.Join('\n', configuration.Interface.Dns),
            ListenPort = Format(configuration.Interface.ListenPort),
            Mtu = Format(configuration.Interface.Mtu),
            Table = configuration.Interface.Table ?? string.Empty,
            RoutingMode = RoutingModeConvergence.Detect(configuration),
            PreUp = configuration.Interface.PreUp,
            PostUp = configuration.Interface.PostUp,
            PreDown = configuration.Interface.PreDown,
            PostDown = configuration.Interface.PostDown,
        };

        foreach (var peer in configuration.Peers)
        {
            session.Peers.Add(new SessionPeer(ToEditorPeer(peer), peer.PresharedKey));
        }

        _editor = session;
        View.SetError(null);
        View.ShowEditor(CreateSnapshot(session));

        if (!session.PendingPrivateKey.IsEmpty)
        {
            var publicKey = await _service.DerivePublicKeyAsync(session.PendingPrivateKey).ConfigureAwait(true);
            if (publicKey.TryGetValue(out var derived) && ReferenceEquals(_editor, session))
            {
                session.PublicKey = derived;
                View.UpdateEditorKeys(true, derived);
            }
        }

        return loaded;
    }

    public async Task BeginCreateFromTextAsync(string profileText)
    {
        ArgumentNullException.ThrowIfNull(profileText);

        var name = WireGuardConfigParser.ReadDeclaredName(profileText) ?? string.Empty;
        var parsed = WireGuardConfigParser.Parse(name, profileText);
        if (!parsed.TryGetValue(out var configuration))
        {
            ShowExpectedError(parsed.Error, "parse");
            return;
        }

        var session = new EditorSession
        {
            IsNew = true,
            Name = configuration.Name,
            PendingPrivateKey = configuration.Interface.PrivateKey,
            Addresses = string.Join('\n', configuration.Interface.Addresses),
            Dns = string.Join('\n', configuration.Interface.Dns),
            ListenPort = Format(configuration.Interface.ListenPort),
            Mtu = Format(configuration.Interface.Mtu),
            Table = configuration.Interface.Table ?? string.Empty,
            RoutingMode = RoutingModeConvergence.Detect(configuration),
            PreUp = configuration.Interface.PreUp,
            PostUp = configuration.Interface.PostUp,
            PreDown = configuration.Interface.PreDown,
            PostDown = configuration.Interface.PostDown,
        };

        foreach (var peer in configuration.Peers)
        {
            session.Peers.Add(new SessionPeer(ToEditorPeer(peer), peer.PresharedKey));
        }

        _editor = session;
        View.SetError(null);
        View.ShowEditor(CreateSnapshot(session));
        View.SetStatus("Review the pasted profile, give it a name and save.");

        if (!session.PendingPrivateKey.IsEmpty)
        {
            var publicKey = await _service.DerivePublicKeyAsync(session.PendingPrivateKey).ConfigureAwait(true);
            if (publicKey.TryGetValue(out var derived) && ReferenceEquals(_editor, session))
            {
                session.PublicKey = derived;
                View.UpdateEditorKeys(true, derived);
            }
        }
    }

    public async Task SaveAsync(EditorInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var session = _editor;
        if (session is null)
        {
            return;
        }

        session.Name = input.Name.Trim();
        session.Addresses = input.Addresses;
        session.Dns = input.Dns;
        session.ListenPort = input.ListenPort;
        session.Mtu = input.Mtu;
        session.Table = input.Table;
        session.RoutingMode = input.RoutingMode;

        var typedKey = input.PrivateKey.Trim();
        if (typedKey.Length > 0)
        {
            session.PendingPrivateKey = SecretKey.FromValue(typedKey);
        }

        var resolved = MergePeers(session, input.Peers);

        var mapped = EditorInputMapper.ToConfiguration(input, session.PendingPrivateKey, resolved);
        if (!mapped.TryGetValue(out var configuration))
        {
            ShowEditorError(EditorField.FromErrorCode(mapped.Error.Code), mapped.Error, "save");
            return;
        }

        configuration = configuration with
        {
            Interface = configuration.Interface with
            {
                PreUp = session.PreUp,
                PostUp = session.PostUp,
                PreDown = session.PreDown,
                PostDown = session.PostDown,
            },
        };

        var converged = RoutingModeConvergence.Apply(configuration, input.RoutingMode);
        if (!converged.TryGetValue(out configuration))
        {
            ShowEditorError(EditorField.FromErrorCode(converged.Error.Code), converged.Error, "save");
            return;
        }

        var saved = await Task.Run(() => session.IsNew ? _service.Create(configuration) : _service.Update(configuration)).ConfigureAwait(true);
        if (!saved.TryGetValue(out _))
        {
            ShowEditorError(EditorField.FromErrorCode(saved.Error.Code), saved.Error, "save");
            return;
        }

        _editor = null;
        _selectedName = configuration.Name;
        View.HideEditor();
        View.SetError(null);
        View.ShowToast("Profile saved.");
        Journal("tunnel.save", $"saved {configuration.Name}");
        await RefreshAsync().ConfigureAwait(true);
        await SelectAsync(configuration.Name).ConfigureAwait(true);
    }

    public void CancelEditor()
    {
        _editor = null;
        View.HideEditor();
        View.SetStatus("Edit cancelled.");

        if (_selectedName is { } name)
        {
            _ = SelectAsync(name);
        }
    }

    public async Task RenameAsync(TunnelRenameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var renamed = await _service.SetDisplayName(input.Name, input.DisplayName).ConfigureAwait(true);
        if (!renamed.TryGetValue(out var shown))
        {
            ShowExpectedError(renamed.Error, "rename");
            return;
        }

        View.HideRename();
        View.SetError(null);
        View.ShowToast(string.Equals(shown, input.Name, StringComparison.Ordinal)
            ? $"Display name cleared for '{input.Name}'."
            : $"Tunnel '{input.Name}' is shown as '{shown}'.");
        Journal("tunnel.rename", $"renamed {input.Name}");
        await RefreshAsync().ConfigureAwait(true);
    }

    public async Task ApplyPolicyAsync(TunnelPolicyInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var detected = _service.RoutingMode(input.Name);
        TunnelRoutingMode? routing = detected.TryGetValue(out var mode) ? mode : null;

        if (routing is { } known)
        {
            var warning = DnsLeakDetector.Detect(known, input.DnsMode);
            if (warning is not null && !await View.ConfirmDnsLeakAsync(warning.Message).ConfigureAwait(true))
            {
                return;
            }
        }

        var saved = await _service
            .SetPolicyAsync(input.Name, new TunnelPolicy(input.AutoReconnect, input.DnsMode, input.SearchDomains))
            .ConfigureAwait(true);
        if (!saved.IsSuccess)
        {
            ShowExpectedError(saved.Error, "policy");
            return;
        }

        View.SetError(null);
        View.ShowDnsLeakWarning(routing is { } applied
            ? DnsLeakDetector.Detect(applied, input.DnsMode)?.Message
            : null);
        Journal("tunnel.policy", $"policy {input.Name} dns={input.DnsMode} reconnect={input.AutoReconnect}");
    }

    public void AddPeer() => AddPeer(new EditorPeerInput(
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty));

    public void AddPeer(EditorPeerInput peer)
    {
        ArgumentNullException.ThrowIfNull(peer);

        if (_editor is null)
        {
            return;
        }

        _editor.Peers.Add(new SessionPeer(peer, null));
        View.AppendEditorPeerRow(peer);
    }

    public void RemovePeer(int index)
    {
        if (_editor is null || index < 0 || index >= _editor.Peers.Count)
        {
            return;
        }

        _editor.Peers.RemoveAt(index);
        View.RemoveEditorPeerRow(index);
    }

    public async Task GenerateKeyPairAsync()
    {
        var session = _editor;
        if (session is null)
        {
            return;
        }

        var generated = await _service.GeneratePrivateKeyAsync().ConfigureAwait(true);
        if (!generated.TryGetValue(out var privateKey))
        {
            ShowEditorError(EditorField.General, generated.Error, "generate");
            return;
        }

        session.PendingPrivateKey = privateKey;

        var publicKey = await _service.DerivePublicKeyAsync(privateKey).ConfigureAwait(true);
        session.PublicKey = publicKey.TryGetValue(out var derived) ? derived : null;

        if (ReferenceEquals(_editor, session))
        {
            View.SetEditorError(EditorField.General, string.Empty);
            View.UpdateEditorKeys(true, session.PublicKey);
            View.SetStatus("Generated a key pair. The private key is held by the editor and is never shown.");
        }
    }

    public async Task DeleteAsync(string name)
    {
        var deleted = await Task.Run(() => _service.DeleteAsync(name)).ConfigureAwait(true);
        if (!deleted.TryGetValue(out _))
        {
            ShowExpectedError(deleted.Error, "delete");
            return;
        }

        View.SetError(null);
        View.ShowToast("Profile deleted.");
        Journal("tunnel.delete", $"deleted {name}");
        await RefreshAsync().ConfigureAwait(true);
    }

    public async Task StartAsync(string name)
    {
        var started = await _service.StartAsync(name).ConfigureAwait(true);
        if (!started.TryGetValue(out var value))
        {
            ShowExpectedError(started.Error, "connect");
            return;
        }

        var dns = await _service.DescribeDnsAsync(name).ConfigureAwait(true);
        var dnsNote = dns.TryGetValue(out var dnsState)
            ? string.Concat(" DNS: ", DnsContainmentPolicy.Describe(DnsContainmentPolicy.Classify(dnsState)), ".")
            : string.Empty;
        var warning = FullTunnelWarning(name);

        View.SetError(null);
        View.ShowToast(string.Concat("Tunnel '", value, "' is connected.", dnsNote, warning));
        Journal("tunnel.up", $"connected {value}");
        await RefreshAsync().ConfigureAwait(true);
    }

    private string FullTunnelWarning(string name)
    {
        if (_routingPrerequisite?.Read() is not { IsSatisfied: false } prerequisite)
        {
            return string.Empty;
        }

        var loaded = _service.LoadConfiguration(name);
        if (!loaded.TryGetValue(out var configuration)
            || RoutingModeConvergence.Detect(configuration) != TunnelRoutingMode.Full)
        {
            return string.Empty;
        }

        return string.Concat(" Warning: the full-tunnel sysctl is missing (", prerequisite.Remediation, ").");
    }

    public async Task StopAsync(string name)
    {
        var stopped = await _service.StopAsync(name).ConfigureAwait(true);
        if (!stopped.TryGetValue(out var value))
        {
            ShowExpectedError(stopped.Error, "disconnect");
            return;
        }

        View.SetError(null);
        View.ShowToast($"Tunnel '{value}' is disconnected.");
        Journal("tunnel.down", $"disconnected {value}");
        await RefreshAsync().ConfigureAwait(true);
    }

    private async Task CheckConnectivityAsync(CancellationToken cancellationToken)
    {
        if (_connectivity is null || _operationsInFlight > 0)
        {
            return;
        }

        var current = await _connectivity.ReadAsync(cancellationToken).ConfigureAwait(true);
        if (current == NetworkConnectivity.Unknown)
        {
            return;
        }

        var previous = _lastConnectivity;
        if (!_connectivityKnown)
        {
            _connectivityKnown = true;
            _lastConnectivity = current;
            return;
        }

        if (current == previous)
        {
            return;
        }

        _lastConnectivity = current;
        Journal("link.connectivity", $"network connectivity {previous} -> {current}");

        var tunnelUp = _lastSummaries?.Any(row => row.Source == TunnelSource.Configuration && row.State == TunnelState.Up) ?? false;
        if (!tunnelUp)
        {
            return;
        }

        if (current is NetworkConnectivity.None or NetworkConnectivity.Limited)
        {
            await NotifyAsync("Network connection lost", "The machine cannot reach the internet.").ConfigureAwait(true);
        }
        else if (previous is NetworkConnectivity.None or NetworkConnectivity.Limited && current == NetworkConnectivity.Full)
        {
            await NotifyAsync("Network connection restored", "The machine is online again.").ConfigureAwait(true);
        }
    }

    private void NotifyTransitions(IReadOnlyList<TunnelSummary> previous, IReadOnlyList<TunnelSummary> current)
    {
        foreach (var row in current)
        {
            if (row.Source != TunnelSource.Configuration)
            {
                continue;
            }

            var before = previous.FirstOrDefault(candidate => string.Equals(candidate.Name, row.Name, StringComparison.Ordinal));
            if (before is null || before.Source != TunnelSource.Configuration || before.State == row.State)
            {
                continue;
            }

            if (before.State == TunnelState.Up && row.State == TunnelState.Down)
            {
                Journal("tunnel.state", $"noticed {row.Name} went down");
                _ = NotifyAsync("VPN connection lost", $"'{row.Name}' went down.");
            }
            else if (before.State == TunnelState.Down && row.State == TunnelState.Up)
            {
                Journal("tunnel.state", $"noticed {row.Name} is back up");
                _ = NotifyAsync("VPN reconnected", $"'{row.Name}' is back up.");
            }
        }
    }

    private async Task NotifyAsync(string title, string body)
    {
        if (_notifier is null)
        {
            return;
        }

        try
        {
            await _notifier.NotifyAsync(title, body).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Warning, $"notification failed: {exception.GetType().Name}");
        }
    }

    public async Task<bool> ConfirmCloseAsync()
    {
        var tunnels = await _service.ListTunnelsAsync().ConfigureAwait(true);
        if (!tunnels.TryGetValue(out var rows))
        {
            tunnels.TryGetError(out var listError);
            ReportCloseFailure(listError);
            return false;
        }

        var connected = rows
            .Where(row => row.State == TunnelState.Up && row.Source == TunnelSource.Configuration)
            .Select(row => row.Name)
            .ToArray();

        if (connected.Length == 0)
        {
            return true;
        }

        View.ShowWindow();
        if (!await View.ConfirmCloseAsync(connected).ConfigureAwait(true))
        {
            return false;
        }

        foreach (var name in connected)
        {
            var stop = await _service.StopAsync(name).ConfigureAwait(true);
            if (!stop.IsSuccess)
            {
                stop.TryGetError(out var stopError);
                ReportCloseFailure(stopError);
                return false;
            }
        }

        return true;
    }

    private void ReportCloseFailure(CoreError? error)
    {
        if (error is null)
        {
            ShowExpectedError("The tunnel could not be disconnected; the window stays open.", "close");
            return;
        }

        _logger?.Log(LogLevel.Warning, $"tunnel.close failed: {error.Code}: {error.Message}");
        View.ShowError(error);
        Journal("tunnel.close", $"close failed: {error.Code}");
    }

    public async Task ImportAsync(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        var stem = Path.GetFileNameWithoutExtension(sourcePath);
        var defaults = new ImportDefaults(sourcePath, TunnelNameRules.FromFileStem(stem), stem);
        var choice = await View.ConfirmImportAsync(defaults).ConfigureAwait(true);
        if (choice is null)
        {
            return;
        }

        View.SetError(null);
        var imported = await Task.Run(() => _service.Import(choice.TunnelName, sourcePath)).ConfigureAwait(true);
        if (!imported.TryGetValue(out _))
        {
            ShowExpectedError(imported.Error, "import");
            return;
        }

        var aliasStored = true;
        (CoreError Error, string Operation)? failure = null;
        if (!string.Equals(choice.DisplayName, choice.TunnelName, StringComparison.Ordinal))
        {
            var named = await _service.SetDisplayName(choice.TunnelName, choice.DisplayName).ConfigureAwait(true);
            if (named.IsFailure)
            {
                aliasStored = false;
                failure = (named.Error, "import");
            }
        }

        var shown = aliasStored && choice.DisplayName.Length > 0 ? choice.DisplayName : choice.TunnelName;
        _selectedName = choice.TunnelName;
        View.ShowToast($"Imported as '{shown}'.");
        Journal("tunnel.import", $"imported {choice.TunnelName}");
        await RefreshAsync().ConfigureAwait(true);
        await SelectAsync(choice.TunnelName).ConfigureAwait(true);

        if (choice.RemoveSource)
        {
            var removed = await Task.Run(() => _service.RemoveSourceFile(sourcePath)).ConfigureAwait(true);
            if (removed.IsFailure)
            {
                failure = (removed.Error, "source");
            }
            else
            {
                Journal("tunnel.source", $"removed the source of {choice.TunnelName}");
            }
        }

        if (failure is { } problem)
        {
            ShowExpectedError(problem.Error, problem.Operation);
        }
    }

    public async Task ExportAsync(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        if (_selectedName is null)
        {
            ShowExpectedError("Select a tunnel before exporting.", "export");
            return;
        }

        var exported = await Task.Run(() => _service.Export(_selectedName, destinationPath)).ConfigureAwait(true);
        if (!exported.TryGetValue(out _))
        {
            ShowExpectedError(exported.Error, "export");
            return;
        }

        View.SetError(null);
        View.ShowToast($"Exported '{_selectedName}'.");
        Journal("tunnel.export", $"exported {_selectedName}");
    }

    private static List<SecretKey?> MergePeers(EditorSession session, IReadOnlyList<EditorPeerInput> inputs)
    {
        var merged = new List<SessionPeer>(inputs.Count);
        var resolved = new List<SecretKey?>(inputs.Count);

        for (var index = 0; index < inputs.Count; index++)
        {
            var peer = inputs[index];
            var previous = index < session.Peers.Count ? session.Peers[index] : null;
            var typed = peer.PresharedKey.Trim();
            var presharedKey = typed.Length > 0 ? SecretKey.FromValue(typed) : previous?.PresharedKey;

            merged.Add(new SessionPeer(peer, presharedKey));
            resolved.Add(presharedKey);
        }

        session.Peers.Clear();
        session.Peers.AddRange(merged);
        return resolved;
    }

    private static EditorSnapshot CreateSnapshot(EditorSession session) => new(
        session.IsNew ? "New tunnel" : $"Edit '{session.Name}'",
        session.IsNew,
        session.Name,
        session.IsNew,
        session.Addresses,
        session.Dns,
        session.ListenPort,
        session.Mtu,
        session.Table,
        session.RoutingMode,
        !session.PendingPrivateKey.IsEmpty,
        session.PublicKey,
        session.Peers.Select(peer => peer.Input).ToArray());

    private void RunGuarded(Func<Task> operation) => PendingOperation = GuardAsync(operation);

    private async Task GuardAsync(Func<Task> operation)
    {
        _operationsInFlight++;
        try
        {
            await operation().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Error, $"tunnel.background: {exception.GetType().Name}: {exception.Message}");
            View.SetError("Unexpected failure; the operation was not completed.");
            SetBusy(false);
        }
        finally
        {
            _operationsInFlight--;
        }
    }

    private TunnelListItem ToListItem(TunnelSummary summary) => new(
        summary.Name,
        summary.State switch
        {
            TunnelState.Up => "Up",
            TunnelState.Down => "Down",
            _ => "Unknown",
        },
        summary.PeerCount switch
        {
            0 => "no peers",
            1 => "1 peer",
            _ => string.Create(CultureInfo.InvariantCulture, $"{summary.PeerCount} peers"),
        },
        summary.Source == TunnelSource.NetworkManager
            ? "NetworkManager"
            : summary.HasConfiguration ? "configured" : "runtime only",
        summary.Note,
        summary.Source,
        summary.DisplayName);

    private static EditorPeerInput ToEditorPeer(PeerConfiguration peer) => new(
        peer.Label ?? string.Empty,
        peer.PublicKey,
        string.Empty,
        string.Join('\n', peer.AllowedIPs),
        peer.Endpoint ?? string.Empty,
        Format(peer.PersistentKeepalive));

    private static string Format(int? value, string fallback = "") =>
        value is { } number ? number.ToString(CultureInfo.InvariantCulture) : fallback;

    private sealed record SessionPeer(EditorPeerInput Input, SecretKey? PresharedKey);

    private sealed class EditorSession
    {
        internal bool IsNew { get; init; }

        internal string Name { get; set; } = string.Empty;

        internal SecretKey PendingPrivateKey { get; set; } = SecretKey.Empty;

        internal string? PublicKey { get; set; }

        internal string Addresses { get; set; } = string.Empty;

        internal string Dns { get; set; } = string.Empty;

        internal string ListenPort { get; set; } = string.Empty;

        internal string Mtu { get; set; } = string.Empty;

        internal string Table { get; set; } = string.Empty;

        internal TunnelRoutingMode RoutingMode { get; set; } = TunnelRoutingMode.Split;

        internal IReadOnlyList<string> PreUp { get; init; } = [];

        internal IReadOnlyList<string> PostUp { get; init; } = [];

        internal IReadOnlyList<string> PreDown { get; init; } = [];

        internal IReadOnlyList<string> PostDown { get; init; } = [];

        internal List<SessionPeer> Peers { get; } = [];
    }
}
