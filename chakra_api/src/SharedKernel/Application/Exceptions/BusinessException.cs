namespace SharedKernel.Application.Exceptions;

/// <summary>
/// Base exception for expected domain and business-rule failures.
/// </summary>
public class BusinessException : Exception
{
    /// <summary>
    /// HTTP status code associated with the failure.
    /// </summary>
    public int Code { get; }

    /// <summary>
    /// Optional machine-readable error code for localization and client branching.
    /// </summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="BusinessException"/> class.
    /// </summary>
    /// <param name="message">Human-readable error message.</param>
    /// <param name="code">HTTP status code (default 400).</param>
    /// <param name="errorCode">Optional machine-readable error code.</param>
    public BusinessException(string message, int code = 400, string? errorCode = null)
        : base(message)
    {
        Code = code;
        ErrorCode = errorCode;
    }
}
