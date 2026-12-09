using Core.Results;

namespace VpnManager.Core.State;

public interface IOperationJournal
{
    Result<string> Record(string operation, string message);
}
