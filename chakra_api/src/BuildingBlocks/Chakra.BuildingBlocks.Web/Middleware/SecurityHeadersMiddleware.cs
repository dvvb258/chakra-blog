using Microsoft.AspNetCore.Http;

namespace Chakra.BuildingBlocks.Web.Middleware;

/// <summary>
/// Injects baseline HTTP security response headers.
/// Note: Request body size limits belong on Kestrel server options and <c>[RequestSizeLimit]</c> endpoint metadata.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecurityHeadersMiddleware"/> class.
    /// </summary>
    /// <param name="next">Next request delegate.</param>
    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Appends security headers before invoking the remainder of the pipeline.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.TryAdd("X-Content-Type-Options", "nosniff");
        headers.TryAdd("X-Frame-Options", "DENY");
        headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");

        return _next(context);
    }
}
