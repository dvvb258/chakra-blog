using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.BuildingBlocks.Web.Extensions;

/// <summary>
/// Single-source-of-truth helpers for resolving trace context and writing unified <see cref="ApiResult{T}"/> responses.
/// </summary>
public static class HttpContextApiResultExtensions
{
    /// <summary>
    /// Resolves the active request trace identifier from <see cref="TraceContextMiddleware"/> or ASP.NET Core fallback.
    /// </summary>
    /// <param name="httpContext">Current HTTP context.</param>
    /// <returns>Trace identifier string.</returns>
    public static string GetTraceId(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Items[TraceContextMiddleware.TraceIdItemKey] as string
            ?? httpContext.TraceIdentifier;
    }

    /// <summary>
    /// Resolves the current UTC timestamp from DI <see cref="TimeProvider"/>.
    /// </summary>
    /// <param name="httpContext">Current HTTP context.</param>
    /// <returns>Current UTC timestamp.</returns>
    public static DateTimeOffset GetUtcNow(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var timeProvider = httpContext.RequestServices?.GetService<TimeProvider>() ?? TimeProvider.System;
        return timeProvider.GetUtcNow();
    }

    /// <summary>
    /// Builds a standardized failure <see cref="ApiResult{T}"/> envelope from <see cref="HttpContext"/>.
    /// </summary>
    /// <param name="httpContext">Current HTTP context.</param>
    /// <param name="statusCode">HTTP status code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="data">Optional structured error details.</param>
    /// <returns>Constructed <see cref="ApiResult{T}"/>.</returns>
    public static ApiResult<object?> CreateApiError(
        this HttpContext httpContext,
        int statusCode,
        string message,
        string errorCode,
        object? data = null)
    {
        return ApiResult<object?>.Fail(
            message,
            statusCode,
            httpContext.GetTraceId(),
            errorCode,
            data,
            httpContext.GetUtcNow());
    }

    /// <summary>
    /// Sets the HTTP status code and writes a standardized failure <see cref="ApiResult{T}"/> JSON body.
    /// </summary>
    /// <param name="httpContext">Current HTTP context.</param>
    /// <param name="statusCode">HTTP status code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="data">Optional structured error details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task WriteApiErrorAsync(
        this HttpContext httpContext,
        int statusCode,
        string message,
        string errorCode,
        object? data = null,
        CancellationToken cancellationToken = default)
    {
        httpContext.Response.StatusCode = statusCode;
        var payload = httpContext.CreateApiError(statusCode, message, errorCode, data);
        await httpContext.Response.WriteAsJsonAsync(payload, cancellationToken);
    }
}
