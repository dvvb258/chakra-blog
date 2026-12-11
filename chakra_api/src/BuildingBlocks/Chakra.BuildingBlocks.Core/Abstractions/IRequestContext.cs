namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Host-agnostic accessor for ambient request metadata (trace ID, target resource, client IP).
/// </summary>
public interface IRequestContext
{
    /// <summary>
    /// Distributed trace identifier for the current operation, if available.
    /// </summary>
    string? TraceId { get; }

    /// <summary>
    /// Target resource or request path, if available.
    /// </summary>
    string? Resource { get; }

    /// <summary>
    /// Originating client IP address, if available.
    /// </summary>
    string? IpAddress { get; }

    /// <summary>
    /// Marks that an audit record has already been queued for the current request
    /// so downstream exception handlers avoid emitting duplicate records.
    /// </summary>
    void MarkAuditRecorded()
    {
    }
}
