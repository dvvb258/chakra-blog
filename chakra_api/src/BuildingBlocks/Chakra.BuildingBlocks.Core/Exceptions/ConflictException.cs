namespace Chakra.BuildingBlocks.Core.Exceptions;

/// <summary>
/// Exception thrown when persistence violates a uniqueness or state conflict constraint.
/// </summary>
public class ConflictException : Exception
{
    /// <summary>
    /// Machine-readable error code for localization and client branching.
    /// </summary>
    public string ErrorCode { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConflictException"/> class.
    /// </summary>
    /// <param name="message">Human-readable conflict message.</param>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="innerException">Optional underlying persistence exception.</param>
    public ConflictException(
        string message = "The resource already exists or violates a uniqueness constraint.",
        string errorCode = "SYSTEM.CONFLICT",
        Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }
}
