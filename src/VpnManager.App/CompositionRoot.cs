using Core.Diagnostics;
using Core.Platform.Linux;
using Core.UI.Hosting;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.Runtime;
using VpnManager.Core.Services;
using VpnManager.Core.State;
using VpnManager.Core.Process;
using VpnManager.App.Notifications;
using VpnManager.App.Diagnostics;
using VpnManager.Core.Notifications;
using VpnManager.App.State;
using ProductOperationJournal = VpnManager.Core.State.IOperationJournal;
using VpnManager.Core.Storage;

namespace VpnManager.App;

public sealed class CompositionRoot
{
    public CompositionRoot(
        CoreHost host,
        string configDirectory,
        bool readOnly = false,
        IProcessRunner? processRunner = null,
        IConfigFileSystem? fileSystem = null,
        IApplicationStateStore? stateStore = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);

        var atomicFiles = new LinuxAtomicFileWriterFactory();
        var platformFileSystem = new LinuxFileSystemAdapter();

        ProcessRunner = processRunner ?? new VpnManager.Core.Process.SystemProcessRunner();
        FileSystem = fileSystem ?? new SystemConfigFileSystem(atomicFiles, platformFileSystem);
        StateStore = stateStore ?? new JsonApplicationStateStore(
            host.Paths.StateFile("state.json"),
            atomicFiles,
            platformFileSystem);
        Logger = new RedactingApplicationLogger(host.Logger);
        Journal = new CoreOperationJournalAdapter(host.Journal);

        Store = new FileSystemWireGuardConfigStore(configDirectory, FileSystem);
        CommandRunner = new WireGuardCommandRunner(ProcessRunner);
        Runtime = new WireGuardRuntimeInspector(CommandRunner);
        CounterReader = new SysfsNetworkCounterReader(FileSystem);
        RoutingPrerequisite = new ProcRoutingPrerequisiteReader(FileSystem);
        NetworkManager = new NmcliNetworkManagerConnections(ProcessRunner);
        DnsState = new ResolvectlDnsStateReader(ProcessRunner);
        Connectivity = new NmcliConnectivityReader(ProcessRunner);
        Notifier = new DesktopNotifier(logger: Logger);
        Service = new TunnelService(
            Store,
            Runtime,
            TunnelScope.User,
            StateStore,
            NetworkManager,
            Environment.UserName,
            readOnly,
            DnsState,
            FileSystem,
            importDirectory: host.Paths.StateDirectory);
    }

    public IProcessRunner ProcessRunner { get; }

    public IApplicationLogger Logger { get; }

    public ProductOperationJournal Journal { get; }

    public IConfigFileSystem FileSystem { get; }

    public IWireGuardCommandRunner CommandRunner { get; }

    public IWireGuardRuntimeInspector Runtime { get; }

    public INetworkCounterReader CounterReader { get; }

    public IRoutingPrerequisiteReader RoutingPrerequisite { get; }

    public INetworkManagerConnections NetworkManager { get; }

    public IDnsStateReader DnsState { get; }

    public IConnectivityReader Connectivity { get; }

    public INotifier Notifier { get; }

    public IApplicationStateStore StateStore { get; }

    public IWireGuardConfigStore Store { get; }

    public TunnelService Service { get; }
}
