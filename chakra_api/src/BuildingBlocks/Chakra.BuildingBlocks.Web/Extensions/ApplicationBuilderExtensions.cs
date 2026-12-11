using Chakra.BuildingBlocks.Core.Application.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Chakra.BuildingBlocks.Web.Extensions;

/// <summary>
/// Application builder middleware extensions for unified HTTP error envelopes.
/// </summary>
public static class ApplicationBuilderExtensions
{
    /// <summary>
    /// Converts empty 4xx/5xx framework responses (such as unmatched 404 routes, 405, or 415)
    /// into standardized <see cref="ApiResult{T}"/> JSON payloads.
    /// </summary>
    /// <param name="app">Application builder.</param>
    /// <returns>The updated application builder.</returns>
    public static IApplicationBuilder UseChakraStatusCodePages(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.UseStatusCodePages(async statusCodeContext =>
        {
            var httpContext = statusCodeContext.HttpContext;
            var response = httpContext.Response;

            if (response.HasStarted || !string.IsNullOrEmpty(response.ContentType))
            {
                return;
            }

            var statusCode = response.StatusCode;
            var (errorCode, message) = statusCode switch
            {
                StatusCodes.Status400BadRequest => ("SYSTEM.INVALID_REQUEST", "Bad request."),
                StatusCodes.Status401Unauthorized => ("AUTH.UNAUTHORIZED", "Authentication is required or token is invalid."),
                StatusCodes.Status403Forbidden => ("AUTH.FORBIDDEN", "You do not have permission to access this resource."),
                StatusCodes.Status404NotFound => ("SYSTEM.NOT_FOUND", "The requested endpoint or resource was not found."),
                StatusCodes.Status405MethodNotAllowed => ("SYSTEM.METHOD_NOT_ALLOWED", "HTTP method is not allowed for this endpoint."),
                StatusCodes.Status415UnsupportedMediaType => ("SYSTEM.UNSUPPORTED_MEDIA_TYPE", "Unsupported request media type."),
                StatusCodes.Status429TooManyRequests => ("SYSTEM.RATE_LIMITED", "Too many requests. Please slow down and try again later."),
                _ when statusCode >= 500 => ("SYSTEM.INTERNAL_ERROR", "An unexpected internal error occurred."),
                _ => ("SYSTEM.REQUEST_FAILED", "Request failed."),
            };

            await httpContext.WriteApiErrorAsync(
                statusCode,
                message,
                errorCode,
                cancellationToken: httpContext.RequestAborted);
        });
    }
}
