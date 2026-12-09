namespace SharedKernel.Application;

/// <summary>
/// Unified API response envelope.
/// </summary>
/// <typeparam name="T">Payload type.</typeparam>
public class ApiResult<T>
{
    /// <summary>
    /// HTTP / business status code.
    /// </summary>
    public int Code { get; set; }

    /// <summary>
    /// Optional machine-readable error code for localization and client handling.
    /// </summary>
    public string? ErrorCode { get; set; }

    /// <summary>
    /// Human-readable status message.
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Response payload.
    /// </summary>
    public T? Data { get; set; }

    /// <summary>
    /// Distributed request trace identifier.
    /// </summary>
    public string? TraceId { get; set; }

    /// <summary>
    /// UTC timestamp of the response.
    /// </summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Creates a successful response envelope.
    /// </summary>
    /// <param name="data">Response payload.</param>
    /// <param name="message">Status message.</param>
    /// <param name="traceId">Trace identifier.</param>
    /// <returns>A 200 OK <see cref="ApiResult{T}"/> instance.</returns>
    public static ApiResult<T> Success(T data, string message = "Success", string? traceId = null)
    {
        return new ApiResult<T>
        {
            Code = 200,
            Message = message,
            Data = data,
            TraceId = traceId,
        };
    }

    /// <summary>
    /// Creates a client-failure response envelope.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="code">HTTP status code.</param>
    /// <param name="traceId">Trace identifier.</param>
    /// <param name="errorCode">Optional machine-readable error code.</param>
    /// <returns>A failure <see cref="ApiResult{T}"/> instance.</returns>
    public static ApiResult<T> Fail(string message, int code = 400, string? traceId = null, string? errorCode = null)
    {
        return new ApiResult<T>
        {
            Code = code,
            ErrorCode = errorCode,
            Message = message,
            Data = default,
            TraceId = traceId,
        };
    }

    /// <summary>
    /// Creates a server-error response envelope.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="code">HTTP status code.</param>
    /// <param name="traceId">Trace identifier.</param>
    /// <param name="errorCode">Optional machine-readable error code.</param>
    /// <returns>An error <see cref="ApiResult{T}"/> instance.</returns>
    public static ApiResult<T> Error(string message, int code = 500, string? traceId = null, string? errorCode = null)
    {
        return new ApiResult<T>
        {
            Code = code,
            ErrorCode = errorCode,
            Message = message,
            Data = default,
            TraceId = traceId,
        };
    }
}
