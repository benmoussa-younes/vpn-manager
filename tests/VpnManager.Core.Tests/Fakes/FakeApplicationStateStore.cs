using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.NetworkManager;
using VpnManager.Core.State;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeApplicationStateStore : IApplicationStateStore
{
    internal ApplicationState State { get; set; } = new();

    internal int Saves { get; private set; }

    internal bool FailLoad { get; set; }

    public Result<ApplicationState> Load() => FailLoad
        ? Result<ApplicationState>.Failure(new CoreError("test.state_load", "the state could not be read"))
        : Result<ApplicationState>.Success(State);

    internal void SeedCreated(string name, TunnelScope scope = TunnelScope.User, NetworkManagerDnsMode? dnsMode = null)
    {
        var entry = new TunnelStateEntry { Name = name, Scope = scope, Source = "created" };
        if (dnsMode is { } mode)
        {
            entry = entry with { DnsMode = mode };
        }

        State = State with
        {
            Tunnels =
            [
                .. State.Tunnels,
                entry,
            ],
        };
    }

    public Result<string> Save(ApplicationState state)
    {
        State = state;
        Saves++;
        return Result<string>.Success("/tmp/benmoussa/vpn-manager/state.json");
    }
}
