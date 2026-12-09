namespace SharedKernel.Application.Exceptions;

/// <summary>
/// Exception thrown when request input validation fails.
/// </summary>
public class ValidationException : BusinessException
{
    /// <summary>
    /// Field-level validation errors (field name to error messages).
    /// </summary>
    public IDictionary<string, string[]> Errors { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationException"/> class.
    /// </summary>
    /// <param name="errors">Validation error map.</param>
    public ValidationException(IDictionary<string, string[]> errors)
        : base("Validation failed.", 422, "SYSTEM.VALIDATION_FAILED")
    {
        Errors = errors;
    }
}
