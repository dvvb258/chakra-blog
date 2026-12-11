using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Web.Middleware;
using Microsoft.AspNetCore.Http;

namespace Chakra.BuildingBlocks.Web.Identity;

/// <summary>
/// ASP.NET Core implementation of <see cref="IRequestContext"/> reading ambient trace, path, and IP from <see cref="HttpContext"/>.
/// </summary>
public sealed class HttpRequestContext : IRequestContext
{
    /// <summary>
    /// <see cref="HttpContext.Items"/> key indicating an audit entry was already recorded for this request.
    /// </summary>
    public const string AuditLogRecordedItemKey = "Chakra.AuditLogRecorded";

    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpRequestContext"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">HTTP context accessor.</param>
    public HttpRequestContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public string? TraceId =>
        _httpContextAccessor.HttpContext?.Items[TraceContextMiddleware.TraceIdItemKey] as string
        ?? _httpContextAccessor.HttpContext?.TraceIdentifier;

    /// <inheritdoc />
    public string? Resource =>
        _httpContextAccessor.HttpContext?.Request.Path.Value;

    /// <inheritdoc />
    public string? IpAddress =>
        _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    /// <inheritdoc />
    public void MarkAuditRecorded()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            httpContext.Items[AuditLogRecordedItemKey] = true;
        }
    }
}
