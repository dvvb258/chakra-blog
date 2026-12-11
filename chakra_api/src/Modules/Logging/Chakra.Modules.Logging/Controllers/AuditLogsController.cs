using Chakra.BuildingBlocks.Web.Authorization;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.Logging.Application.AuditLogs;
using Chakra.Modules.Logging.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Chakra.Modules.Logging.Controllers;

/// <summary>
/// Administrative endpoints for querying audit and unhandled exception logs.
/// </summary>
[Route("api/admin/logging/audit-logs")]
public sealed class AuditLogsController(ISender sender) : BaseApiController
{
    /// <summary>
    /// Queries paginated audit and exception logs.
    /// </summary>
    /// <param name="userId">Optional user ID filter.</param>
    /// <param name="action">Optional action substring filter.</param>
    /// <param name="traceId">Optional trace ID filter.</param>
    /// <param name="isSuccess">Optional success filter.</param>
    /// <param name="fromUtc">Optional UTC start timestamp.</param>
    /// <param name="toUtc">Optional UTC end timestamp.</param>
    /// <param name="pageIndex">1-based page index.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged list of audit log DTOs.</returns>
    [HttpGet]
    [RequirePermission(LoggingPermissions.AuditLogView)]
    public async Task<IActionResult> GetPaged(
        [FromQuery] long? userId = null,
        [FromQuery] string? action = null,
        [FromQuery] string? traceId = null,
        [FromQuery] bool? isSuccess = null,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => FromResult(await sender.Send(
            new GetAuditLogsQuery(userId, action, traceId, isSuccess, fromUtc, toUtc, pageIndex, pageSize),
            cancellationToken));

    /// <summary>
    /// Retrieves full details (including exception stack trace if any) for a single audit log record.
    /// </summary>
    /// <param name="id">Audit log identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Detailed audit log DTO.</returns>
    [HttpGet("{id:long}")]
    [RequirePermission(LoggingPermissions.AuditLogView)]
    public async Task<IActionResult> GetById([FromRoute] long id, CancellationToken cancellationToken = default)
        => FromResult(await sender.Send(new GetAuditLogByIdQuery(id), cancellationToken));
}
