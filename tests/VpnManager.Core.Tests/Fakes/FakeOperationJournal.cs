using Core.Results;
using VpnManager.Core.State;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeOperationJournal : IOperationJournal
{
    internal List<(string Operation, string Message)> Entries { get; } = [];

    public Result<string> Record(string operation, string message)
    {
        Entries.Add((operation, message));
        return Result<string>.Success("/tmp/benmoussa/vpn-manager/journal.log");
    }
}
