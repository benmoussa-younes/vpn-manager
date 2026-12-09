using Core.Results;

namespace VpnManager.Core.Runtime;

public interface INetworkCounterReader
{
    Result<NetworkCounters> Read(string interfaceName);
}
