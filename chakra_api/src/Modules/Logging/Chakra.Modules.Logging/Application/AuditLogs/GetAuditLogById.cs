using System.Data.Common;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Data.Dapper;
using Dapper;

namespace Chakra.Modules.Logging.Application.AuditLogs;

/// <summary>
/// Full diagnostic detail DTO for an individual audit or exception log entry.
/// </summary>
public sealed record AuditLogDetailDto
{
    /// <summary>Snowflake identifier.</summary>
    public long Id { get; init; }

    /// <summary>Request trace identifier.</summary>
    public string? TraceId { get; init; }

    /// <summary>User identifier.</summary>
    public long? UserId { get; init; }

    /// <summary>Username snapshot.</summary>
    public string? Username { get; init; }

    /// <summary>Operation or command name.</summary>
    public string Action { get; init; } = string.Empty;

    /// <summary>Target resource.</summary>
    public string? Resource { get; init; }

    /// <summary>Optional sanitized request payload summary.</summary>
    public string? RequestPayload { get; init; }

    /// <summary>Success indicator.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Optional error code.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Optional error message.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Optional stack trace or contextual exception details.</summary>
    public string? Details { get; init; }

    /// <summary>Duration in milliseconds.</summary>
    public long DurationMs { get; init; }

    /// <summary>Client IP address.</summary>
    public string? IpAddress { get; init; }

    /// <summary>Occurrence UTC timestamp.</summary>
    public DateTimeOffset OccurredAt { get; init; }
}

/// <summary>
/// Query retrieving full details for a single audit log record by ID.
/// </summary>
/// <param name="Id">Audit log identifier.</param>
public sealed record GetAuditLogByIdQuery(long Id) : IQuery<Result<AuditLogDetailDto>>;

/// <summary>
/// Handles <see cref="GetAuditLogByIdQuery"/> via Dapper against <c>logging.audit_logs</c>.
/// </summary>
public sealed class GetAuditLogByIdHandler(IDbConnectionFactory connectionFactory)
    : IQueryHandler<GetAuditLogByIdQuery, Result<AuditLogDetailDto>>
{
    /// <inheritdoc />
    public async Task<Result<AuditLogDetailDto>> Handle(
        GetAuditLogByIdQuery request,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id, trace_id, user_id, username, action, resource, request_payload,
                   is_success, error_code, error_message, details, duration_ms, ip_address, occurred_at
            FROM logging.audit_logs
            WHERE id = @id
            LIMIT 1;
            """;

        await using var connection = (DbConnection)connectionFactory.CreateConnection(LoggingModule.ConnectionName);
        await connection.OpenAsync(cancellationToken);

        var detail = await connection.QuerySingleOrDefaultAsync<AuditLogDetailDto>(
            new CommandDefinition(sql, new { id = request.Id }, cancellationToken: cancellationToken));

        return detail is null
            ? Result<AuditLogDetailDto>.NotFound("LOGGING.AUDIT_LOG_NOT_FOUND", $"Audit log '{request.Id}' was not found.")
            : Result.Success(detail);
    }
}
