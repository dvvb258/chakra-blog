namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Represents an asynchronous operation or exception audit record queued for background persistence.
/// </summary>
/// <param name="ActionName">Operation or command name.</param>
/// <param name="UserId">Authenticated user ID, if available.</param>
/// <param name="Username">Authenticated username, if available.</param>
/// <param name="IsSuccess">Whether the operation succeeded.</param>
/// <param name="ErrorCode">Optional machine-readable error code or exception type.</param>
/// <param name="DurationMs">Execution duration in milliseconds.</param>
/// <param name="OccurredAt">UTC timestamp when the operation occurred.</param>
/// <param name="TraceId">Optional distributed trace identifier.</param>
/// <param name="Resource">Optional target resource identifier or request path.</param>
/// <param name="RequestPayload">Optional sanitized request payload summary.</param>
/// <param name="IpAddress">Optional client IP address.</param>
/// <param name="Details">Optional structured exception or contextual details.</param>
/// <param name="ErrorMessage">Optional human-readable error message on failure.</param>
public sealed record AuditLogEntry(
    string ActionName,
    long? UserId,
    string? Username,
    bool IsSuccess,
    string? ErrorCode,
    long DurationMs,
    DateTimeOffset OccurredAt,
    string? TraceId = null,
    string? Resource = null,
    string? RequestPayload = null,
    string? IpAddress = null,
    string? Details = null,
    string? ErrorMessage = null);
