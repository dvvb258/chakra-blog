namespace Chakra.BuildingBlocks.Core.Exceptions;

/// <summary>
/// Exception thrown on optimistic concurrency version conflicts during persistence.
/// </summary>
public class ConcurrencyException : Exception
{
    /// <summary>
    /// Machine-readable error code.
    /// </summary>
    public string ErrorCode => "SYSTEM.CONCURRENCY_CONFLICT";

    /// <summary>
    /// Initializes a new instance of the <see cref="ConcurrencyException"/> class.
    /// </summary>
    /// <param name="message">Conflict message.</param>
    /// <param name="innerException">Optional underlying persistence exception.</param>
    public ConcurrencyException(
        string message = "The resource was modified by another request. Please refresh and retry.",
        Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
