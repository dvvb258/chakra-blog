namespace Chakra.BuildingBlocks.Core.Application.Results;

/// <summary>
/// Categorizes expected application-layer business failures without coupling to HTTP status codes.
/// </summary>
public enum ErrorType
{
    /// <summary>
    /// No error occurred.
    /// </summary>
    None = 0,

    /// <summary>
    /// General business-rule or state-transition failure (maps to HTTP 400).
    /// </summary>
    Failure = 1,

    /// <summary>
    /// Input or business validation failure (maps to HTTP 422).
    /// </summary>
    Validation = 2,

    /// <summary>
    /// Target entity or resource does not exist (maps to HTTP 404).
    /// </summary>
    NotFound = 3,

    /// <summary>
    /// Uniqueness or resource state conflict (maps to HTTP 409).
    /// </summary>
    Conflict = 4,

    /// <summary>
    /// Authenticated caller lacks permission for the business operation (maps to HTTP 403).
    /// </summary>
    Forbidden = 5,

    /// <summary>
    /// Caller authentication failed or credentials are invalid (maps to HTTP 401).
    /// </summary>
    Unauthorized = 6,
}
