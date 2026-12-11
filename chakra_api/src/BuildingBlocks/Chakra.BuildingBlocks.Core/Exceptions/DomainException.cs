namespace Chakra.BuildingBlocks.Core.Exceptions;

/// <summary>
/// Exception thrown when an unexpected domain invariant is violated inside an aggregate or domain service.
/// Expected business failures should prefer returning <see cref="Application.Results.Result"/>.
/// </summary>
public class DomainException : Exception
{
    /// <summary>
    /// Machine-readable error code for localization and client branching.
    /// </summary>
    public string ErrorCode { get; }

    /// <summary>
    /// Suggested HTTP status code (defaults to 400 Bad Request).
    /// </summary>
    public int StatusCode { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="DomainException"/> class.
    /// </summary>
    /// <param name="message">Human-readable error message.</param>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="statusCode">Suggested HTTP status code (defaults to 400).</param>
    public DomainException(
        string message,
        string errorCode = "SYSTEM.DOMAIN_RULE_VIOLATION",
        int statusCode = 400)
        : base(message)
    {
        ErrorCode = errorCode;
        StatusCode = statusCode;
    }
}
