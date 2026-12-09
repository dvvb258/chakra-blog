namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Non-blocking bounded queue abstraction for audit and unhandled exception log entries.
/// </summary>
public interface IAuditLogQueue
{
    /// <summary>
    /// Attempts to enqueue an audit record without blocking the caller thread.
    /// </summary>
    /// <param name="entry">Audit log record.</param>
    /// <returns><c>true</c> if accepted into the queue; otherwise <c>false</c>.</returns>
    bool TryEnqueue(AuditLogEntry entry);
}
