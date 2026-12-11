using System.Data.Common;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Pagination;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Data.Dapper;
using Dapper;
using FluentValidation;

namespace Chakra.Modules.Logging.Application.AuditLogs;

/// <summary>
/// Read-only DTO representing a persisted audit log summary record.
/// Uses init-only properties with an implicit parameterless constructor for Dapper snake_case mapping.
/// </summary>
public sealed record AuditLogDto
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

    /// <summary>Success indicator.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Optional error code.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Optional human-readable error message.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Duration in milliseconds.</summary>
    public long DurationMs { get; init; }

    /// <summary>Client IP address.</summary>
    public string? IpAddress { get; init; }

    /// <summary>Occurrence UTC timestamp.</summary>
    public DateTimeOffset OccurredAt { get; init; }
}

/// <summary>
/// Paginated query for audit and exception log records.
/// </summary>
/// <param name="UserId">Optional user ID filter.</param>
/// <param name="Action">Optional action substring filter.</param>
/// <param name="TraceId">Optional exact trace ID filter.</param>
/// <param name="IsSuccess">Optional success filter.</param>
/// <param name="FromUtc">Optional inclusive UTC start timestamp.</param>
/// <param name="ToUtc">Optional inclusive UTC end timestamp.</param>
/// <param name="PageIndex">1-based page index.</param>
/// <param name="PageSize">Page size (1..100).</param>
public sealed record GetAuditLogsQuery(
    long? UserId = null,
    string? Action = null,
    string? TraceId = null,
    bool? IsSuccess = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    int PageIndex = 1,
    int PageSize = 20) : IQuery<Result<PagedResult<AuditLogDto>>>;

/// <summary>
/// Validator for <see cref="GetAuditLogsQuery"/>.
/// </summary>
public sealed class GetAuditLogsQueryValidator : AbstractValidator<GetAuditLogsQuery>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetAuditLogsQueryValidator"/> class.
    /// </summary>
    public GetAuditLogsQueryValidator()
    {
        RuleFor(x => x.PageIndex).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x)
            .Must(x => !x.FromUtc.HasValue || !x.ToUtc.HasValue || x.FromUtc <= x.ToUtc)
            .WithMessage("FromUtc must be earlier than or equal to ToUtc.");
    }
}

/// <summary>
/// Handles <see cref="GetAuditLogsQuery"/> via dynamic parameterized Dapper SQL against <c>logging.audit_logs</c>.
/// </summary>
public sealed class GetAuditLogsHandler(IDbConnectionFactory connectionFactory)
    : IQueryHandler<GetAuditLogsQuery, Result<PagedResult<AuditLogDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<AuditLogDto>>> Handle(
        GetAuditLogsQuery request,
        CancellationToken cancellationToken)
    {
        var safePageIndex = Math.Max(1, request.PageIndex);
        var safePageSize = Math.Clamp(request.PageSize, 1, 100);
        var offset = PaginationHelper.CalculateOffset(safePageIndex, safePageSize);

        var parameters = new DynamicParameters();
        var conditions = new List<string>();

        if (request.UserId.HasValue)
        {
            conditions.Add("user_id = @userId");
            parameters.Add("userId", request.UserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Action))
        {
            conditions.Add("action ILIKE @action ESCAPE '\\'");
            parameters.Add("action", SqlLikeHelper.WrapContainsPattern(request.Action));
        }

        if (!string.IsNullOrWhiteSpace(request.TraceId))
        {
            conditions.Add("trace_id = @traceId");
            parameters.Add("traceId", request.TraceId.Trim());
        }

        if (request.IsSuccess.HasValue)
        {
            conditions.Add("is_success = @isSuccess");
            parameters.Add("isSuccess", request.IsSuccess.Value);
        }

        if (request.FromUtc.HasValue)
        {
            conditions.Add("occurred_at >= @fromUtc");
            parameters.Add("fromUtc", request.FromUtc.Value);
        }

        if (request.ToUtc.HasValue)
        {
            conditions.Add("occurred_at <= @toUtc");
            parameters.Add("toUtc", request.ToUtc.Value);
        }

        parameters.Add("limit", safePageSize);
        parameters.Add("offset", offset);

        var whereClause = conditions.Count > 0
            ? $"WHERE {string.Join(" AND ", conditions)}"
            : string.Empty;

        var sql = $"""
            SELECT COUNT(1)
            FROM logging.audit_logs
            {whereClause};

            SELECT id, trace_id, user_id, username, action, resource, is_success,
                   error_code, error_message, duration_ms, ip_address, occurred_at
            FROM logging.audit_logs
            {whereClause}
            ORDER BY occurred_at DESC, id DESC
            LIMIT @limit OFFSET @offset;
            """;

        await using var connection = (DbConnection)connectionFactory.CreateConnection(LoggingModule.ConnectionName);
        await connection.OpenAsync(cancellationToken);

        await using var multi = await connection.QueryMultipleAsync(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));

        var total = await multi.ReadSingleAsync<long>();
        var items = (await multi.ReadAsync<AuditLogDto>()).ToList();

        return Result.Success(new PagedResult<AuditLogDto>
        {
            Items = items,
            Total = total,
            PageIndex = safePageIndex,
            PageSize = safePageSize,
        });
    }
}
