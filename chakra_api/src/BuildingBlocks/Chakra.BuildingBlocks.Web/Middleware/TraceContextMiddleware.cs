using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Chakra.BuildingBlocks.Web.Middleware;

/// <summary>
/// Resolves or generates <c>X-Trace-Id</c>, attaches it to response headers and log scope,
/// and logs warnings for slow requests exceeding 500ms.
/// </summary>
public sealed class TraceContextMiddleware
{
    /// <summary>
    /// HTTP header name carrying the distributed trace identifier.
    /// </summary>
    public const string TraceIdHeaderName = "X-Trace-Id";

    /// <summary>
    /// <see cref="HttpContext.Items"/> key storing the active trace identifier.
    /// </summary>
    public const string TraceIdItemKey = "TraceId";

    private const double SlowRequestThresholdMs = 500.0;

    private readonly RequestDelegate _next;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TraceContextMiddleware> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TraceContextMiddleware"/> class.
    /// </summary>
    /// <param name="next">Next request delegate.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public TraceContextMiddleware(
        RequestDelegate next,
        TimeProvider timeProvider,
        ILogger<TraceContextMiddleware> logger)
    {
        _next = next;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Processes the incoming HTTP request with trace context propagation.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = ResolveTraceId(context);
        context.Items[TraceIdItemKey] = traceId;
        context.Response.Headers[TraceIdHeaderName] = traceId;

        var startTimestamp = _timeProvider.GetTimestamp();

        using (_logger.BeginScope(new Dictionary<string, object> { [TraceIdItemKey] = traceId }))
        {
            await _next(context);
        }

        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        if (elapsedMs > SlowRequestThresholdMs)
        {
            _logger.LogWarning(
                "Slow HTTP request detected: {Method} {Path} responded {StatusCode} in {ElapsedMs:F1}ms.",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.StatusCode,
                elapsedMs);
        }
    }

    private static string ResolveTraceId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(TraceIdHeaderName, out var headerValues))
        {
            var candidate = headerValues.FirstOrDefault()?.Trim();
            if (!string.IsNullOrEmpty(candidate) && candidate.Length <= 64 && IsSafeTraceToken(candidate))
            {
                return candidate;
            }
        }

        return Activity.Current?.Id ?? context.TraceIdentifier;
    }

    private static bool IsSafeTraceToken(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                return false;
            }
        }

        return true;
    }
}
