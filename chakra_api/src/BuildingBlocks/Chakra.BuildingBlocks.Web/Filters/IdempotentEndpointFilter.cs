using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.BuildingBlocks.Web.Filters;

/// <summary>
/// Endpoint filter evaluating <c>X-Idempotency-Key</c> atomically against <see cref="ICacheService"/>
/// to prevent duplicate submissions caused by double clicks or network retries.
/// </summary>
public sealed class IdempotentEndpointFilter : IEndpointFilter
{
    /// <summary>
    /// Request header carrying the client-generated idempotency key.
    /// </summary>
    public const string IdempotencyKeyHeader = "X-Idempotency-Key";

    private readonly TimeSpan _ttl;

    /// <summary>
    /// Initializes a new instance of the <see cref="IdempotentEndpointFilter"/> class.
    /// </summary>
    /// <param name="ttlSeconds">Lock duration in seconds (default 10s).</param>
    public IdempotentEndpointFilter(int ttlSeconds = 10)
    {
        _ttl = TimeSpan.FromSeconds(Math.Max(1, ttlSeconds));
    }

    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var (conflictResult, lease) = await TryAcquireAsync(context.HttpContext, _ttl);
        if (conflictResult is not null)
        {
            return Results.Json(conflictResult, statusCode: StatusCodes.Status409Conflict);
        }

        try
        {
            var result = await next(context);
            if (lease is not null && ShouldReleaseOnStatus(context.HttpContext.Response.StatusCode))
            {
                await lease.ReleaseAsync();
            }

            return result;
        }
        catch
        {
            if (lease is not null)
            {
                await lease.ReleaseAsync();
            }

            throw;
        }
    }

    internal static async Task<(ApiResult<object?>? Conflict, IdempotencyLease? Lease)> TryAcquireAsync(
        HttpContext httpContext,
        TimeSpan ttl)
    {
        if (!httpContext.Request.Headers.TryGetValue(IdempotencyKeyHeader, out var values))
        {
            return (null, null);
        }

        var key = values.FirstOrDefault()?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return (null, null);
        }

        var cacheService = httpContext.RequestServices.GetService<ICacheService>();
        if (cacheService is null)
        {
            return (null, null);
        }

        var currentUser = httpContext.RequestServices.GetService<ICurrentUser>();
        var actorScope = currentUser?.IsAuthenticated == true
            ? $"u:{currentUser.UserId}"
            : $"ip:{httpContext.Connection.RemoteIpAddress}";
        var cacheKey = $"idempotency:{actorScope}:{httpContext.Request.Method}:{httpContext.Request.Path.Value}:{key}";

        var acquired = await cacheService.TrySetAsync(cacheKey, "1", ttl, httpContext.RequestAborted);
        if (!acquired)
        {
            var traceId = httpContext.Items[TraceContextMiddleware.TraceIdItemKey] as string
                ?? httpContext.TraceIdentifier;
            var timeProvider = httpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;

            var conflict = ApiResult<object?>.Fail(
                message: "Duplicate request detected. Please do not resubmit.",
                code: StatusCodes.Status409Conflict,
                traceId: traceId,
                errorCode: "SYSTEM.DUPLICATE_REQUEST",
                timestamp: timeProvider.GetUtcNow());

            return (conflict, null);
        }

        return (null, new IdempotencyLease(cacheService, cacheKey));
    }

    internal static bool ShouldReleaseOnStatus(int statusCode) =>
        statusCode == StatusCodes.Status422UnprocessableEntity || statusCode >= StatusCodes.Status500InternalServerError;

    internal sealed class IdempotencyLease
    {
        private readonly ICacheService _cacheService;
        private readonly string _cacheKey;

        public IdempotencyLease(ICacheService cacheService, string cacheKey)
        {
            _cacheService = cacheService;
            _cacheKey = cacheKey;
        }

        public Task ReleaseAsync() => _cacheService.RemoveAsync(_cacheKey, CancellationToken.None);
    }
}
