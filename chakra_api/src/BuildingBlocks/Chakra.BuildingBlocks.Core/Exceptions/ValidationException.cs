namespace Chakra.BuildingBlocks.Core.Exceptions;

/// <summary>
/// Exception thrown by the validation pipeline when request input fails FluentValidation rules.
/// </summary>
public class ValidationException : Exception
{
    /// <summary>
    /// Machine-readable error code.
    /// </summary>
    public string ErrorCode => "SYSTEM.VALIDATION_FAILED";

    /// <summary>
    /// Field-level validation errors keyed by property name.
    /// </summary>
    public IDictionary<string, string[]> Errors { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationException"/> class.
    /// </summary>
    /// <param name="errors">Validation error map.</param>
    public ValidationException(IDictionary<string, string[]> errors)
        : base("Validation failed.")
    {
        Errors = errors;
    }
}
