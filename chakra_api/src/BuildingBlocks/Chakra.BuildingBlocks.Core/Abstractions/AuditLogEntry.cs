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
    string? ErrorMessage = null)
{
    /// <summary>
    /// Formats exception type names and stack frames without raw exception messages
    /// so sensitive values (e.g., connection strings or SQL parameters) are never persisted to audit logs.
    /// </summary>
    /// <param name="exception">Unhandled exception.</param>
    /// <returns>Sanitized type and stack trace string.</returns>
    public static string SanitizeExceptionDetails(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var typeChain = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            typeChain.Add(current.GetType().FullName ?? current.GetType().Name);
        }

        var header = string.Join(" -> ", typeChain);
        return string.IsNullOrWhiteSpace(exception.StackTrace)
            ? header
            : $"{header}{Environment.NewLine}{exception.StackTrace}";
    }
}
