using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.BuildingBlocks.Web.Controllers;

/// <summary>
/// Base API controller providing standardized <see cref="ApiResult{T}"/> and <see cref="Result"/> mapping helpers.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public abstract class BaseApiController : ControllerBase
{
    /// <summary>
    /// Returns a standardized 200 OK response envelope.
    /// </summary>
    /// <typeparam name="T">Payload type.</typeparam>
    /// <param name="data">Response payload.</param>
    /// <param name="message">Human-readable status message.</param>
    /// <returns>Formatted <see cref="OkObjectResult"/>.</returns>
    protected IActionResult Success<T>(T data, string message = "Success")
    {
        return Ok(ApiResult<T>.Success(data, message, GetTraceId(), GetUtcNow()));
    }

    /// <summary>
    /// Converts a non-generic application <see cref="Result"/> into an HTTP <see cref="IActionResult"/>
    /// wrapped in <see cref="ApiResult{T}"/>.
    /// </summary>
    /// <param name="result">Application result.</param>
    /// <param name="successMessage">Message returned on success.</param>
    /// <returns>Mapped HTTP action result.</returns>
    protected IActionResult FromResult(Result result, string successMessage = "Success")
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsSuccess)
        {
            return Ok(ApiResult<object?>.Success(null, successMessage, GetTraceId(), GetUtcNow()));
        }

        return MapFailure<object?>(result);
    }

    /// <summary>
    /// Converts a typed application <see cref="Result{T}"/> into an HTTP <see cref="IActionResult"/>
    /// wrapped in <see cref="ApiResult{T}"/>.
    /// </summary>
    /// <typeparam name="T">Payload type.</typeparam>
    /// <param name="result">Typed application result.</param>
    /// <param name="successMessage">Message returned on success.</param>
    /// <returns>Mapped HTTP action result.</returns>
    protected IActionResult FromResult<T>(Result<T> result, string successMessage = "Success")
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsSuccess)
        {
            return Ok(ApiResult<T>.Success(result.Value, successMessage, GetTraceId(), GetUtcNow()));
        }

        return MapFailure<T>(result);
    }

    private ObjectResult MapFailure<T>(Result result)
    {
        var statusCode = result.ErrorType switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status400BadRequest,
        };

        var payload = ApiResult<T>.Fail(
            message: result.ErrorMessage ?? "Request failed.",
            code: statusCode,
            traceId: GetTraceId(),
            errorCode: result.ErrorCode,
            timestamp: GetUtcNow());

        return StatusCode(statusCode, payload);
    }

    private string GetTraceId()
    {
        return HttpContext?.Items[TraceContextMiddleware.TraceIdItemKey] as string
            ?? HttpContext?.TraceIdentifier
            ?? string.Empty;
    }

    private DateTimeOffset GetUtcNow()
    {
        var timeProvider = HttpContext?.RequestServices?.GetService<TimeProvider>() ?? TimeProvider.System;
        return timeProvider.GetUtcNow();
    }
}
