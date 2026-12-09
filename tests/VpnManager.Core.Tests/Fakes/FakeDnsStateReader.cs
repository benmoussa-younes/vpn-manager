using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.Runtime;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeDnsStateReader : IDnsStateReader
{
    internal DnsState? State { get; set; }

    internal CoreError? Error { get; set; }

    internal List<string> Read { get; } = [];

    public Task<Result<DnsState>> ReadAsync(string interfaceName, CancellationToken cancellationToken = default)
    {
        Read.Add(interfaceName);

        return Task.FromResult(Error is not null
            ? Result<DnsState>.Failure(Error)
            : State is not null
                ? Result<DnsState>.Success(State)
                : Result<DnsState>.Failure(WireGuardErrors.DnsUnavailable()));
    }
}
