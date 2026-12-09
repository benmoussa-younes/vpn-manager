using Core.Results;
using VpnManager.Core.State;
using CoreJournal = Core.Diagnostics.IOperationJournal;

namespace VpnManager.App;

internal sealed class CoreOperationJournalAdapter : IOperationJournal
{
    private readonly CoreJournal _inner;

    internal CoreOperationJournalAdapter(CoreJournal inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public Result<string> Record(string operation, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(message);

        _inner.Record(operation, message);
        return Result<string>.Success(string.Empty);
    }
}
