using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Chakra.BuildingBlocks.Web.Filters;

/// <summary>
/// Action filter attribute guarding MVC controller endpoints against duplicate submissions via <c>X-Idempotency-Key</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class IdempotentAttribute : Attribute, IAsyncActionFilter
{
    private readonly TimeSpan _ttl;

    /// <summary>
    /// Initializes a new instance of the <see cref="IdempotentAttribute"/> class.
    /// </summary>
    /// <param name="ttlSeconds">Short-lived idempotency lock duration in seconds (default 10s).</param>
    public IdempotentAttribute(int ttlSeconds = 10)
    {
        _ttl = TimeSpan.FromSeconds(Math.Max(1, ttlSeconds));
    }

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var conflictResult = await IdempotentEndpointFilter.TryAcquireAsync(context.HttpContext, _ttl);
        if (conflictResult is not null)
        {
            context.Result = new ConflictObjectResult(conflictResult);
            return;
        }

        await next();
    }
}
