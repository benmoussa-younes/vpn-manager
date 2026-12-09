using Core.Results;

namespace VpnManager.Core.State;

/// <summary>
/// An append-only record of what the application did. It is a seam because it
/// crosses the file-system boundary; the Core states what to record, the adapter
/// decides where it goes.
/// </summary>
public interface IOperationJournal
{
    /// <summary>Appends one line to the journal.</summary>
    /// <param name="operation">The stable operation name, for example <c>tunnel.up</c>; it never carries a secret.</param>
    /// <param name="message">The outcome detail; it must never contain a secret.</param>
    /// <returns>The journal path, or a failure.</returns>
    Result<string> Record(string operation, string message);
}
