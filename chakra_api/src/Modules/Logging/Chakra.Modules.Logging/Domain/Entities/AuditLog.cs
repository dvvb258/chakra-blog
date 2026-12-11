using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.Modules.Logging.Domain.Entities;

/// <summary>
/// Persisted audit and unhandled-exception record stored in <c>logging.audit_logs</c>.
/// Inherits lightweight <see cref="Entity"/> without soft-delete or optimistic concurrency columns.
/// </summary>
public sealed class AuditLog : Entity
{
    /// <summary>
    /// Distributed request trace identifier.
    /// </summary>
    public string? TraceId { get; private set; }

    /// <summary>
    /// Authenticated user identifier, if available.
    /// </summary>
    public long? UserId { get; private set; }

    /// <summary>
    /// Authenticated username snapshot, if available.
    /// </summary>
    public string? Username { get; private set; }

    /// <summary>
    /// Command or HTTP operation name.
    /// </summary>
    public string Action { get; private set; } = string.Empty;

    /// <summary>
    /// Target resource path or identifier, if available.
    /// </summary>
    public string? Resource { get; private set; }

    /// <summary>
    /// Optional sanitized request payload summary.
    /// </summary>
    public string? RequestPayload { get; private set; }

    /// <summary>
    /// Whether the operation succeeded.
    /// </summary>
    public bool IsSuccess { get; private set; }

    /// <summary>
    /// Machine-readable error code or exception type name on failure.
    /// </summary>
    public string? ErrorCode { get; private set; }

    /// <summary>
    /// Short error summary on failure.
    /// </summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>
    /// Optional detailed diagnostic or stack-trace information.
    /// </summary>
    public string? Details { get; private set; }

    /// <summary>
    /// Execution duration in milliseconds.
    /// </summary>
    public long DurationMs { get; private set; }

    /// <summary>
    /// Client IP address snapshot, if available.
    /// </summary>
    public string? IpAddress { get; private set; }

    /// <summary>
    /// UTC timestamp when the audited operation occurred.
    /// </summary>
    public DateTimeOffset OccurredAt { get; private set; }

    private AuditLog()
    {
    }

    /// <summary>
    /// Materializes a persistent <see cref="AuditLog"/> entity from a queued <see cref="AuditLogEntry"/>.
    /// </summary>
    /// <param name="entry">Queued audit log entry.</param>
    /// <returns>A newly initialized <see cref="AuditLog"/>.</returns>
    public static AuditLog FromEntry(AuditLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new AuditLog
        {
            Id = SnowflakeIdGenerator.NextId(),
            TraceId = Truncate(entry.TraceId, 64),
            UserId = entry.UserId,
            Username = Truncate(entry.Username, 128),
            Action = Truncate(entry.ActionName, 256) ?? "Unknown",
            Resource = Truncate(entry.Resource, 512),
            RequestPayload = Truncate(entry.RequestPayload, 4000),
            IsSuccess = entry.IsSuccess,
            ErrorCode = Truncate(entry.ErrorCode, 128),
            ErrorMessage = entry.IsSuccess ? null : Truncate(entry.ErrorMessage, 512),
            Details = Truncate(entry.Details, 8000),
            DurationMs = entry.DurationMs,
            IpAddress = Truncate(entry.IpAddress, 64),
            OccurredAt = entry.OccurredAt,
        };
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }
}
