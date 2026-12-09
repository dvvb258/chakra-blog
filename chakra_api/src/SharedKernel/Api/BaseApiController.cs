using Microsoft.AspNetCore.Mvc;
using SharedKernel.Application;

namespace SharedKernel.Api;

/// <summary>
/// Base controller providing standardized <see cref="ApiResult{T}"/> response helpers.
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
        var traceId = HttpContext.Items["TraceId"] as string
                      ?? HttpContext.TraceIdentifier;
        return Ok(ApiResult<T>.Success(data, message, traceId));
    }
}
