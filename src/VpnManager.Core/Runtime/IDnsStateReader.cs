using Core.Results;

namespace VpnManager.Core.Runtime;

public interface IDnsStateReader
{
    Task<Result<DnsState>> ReadAsync(string interfaceName, CancellationToken cancellationToken = default);
}
