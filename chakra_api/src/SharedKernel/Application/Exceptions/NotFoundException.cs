namespace SharedKernel.Application.Exceptions;

/// <summary>
/// Exception thrown when a requested resource cannot be found.
/// </summary>
public class NotFoundException : BusinessException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotFoundException"/> class.
    /// </summary>
    /// <param name="message">Not-found error message.</param>
    public NotFoundException(string message)
        : base(message, 404, "SYSTEM.NOT_FOUND")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NotFoundException"/> class for a specific entity.
    /// </summary>
    /// <param name="entityName">Entity name.</param>
    /// <param name="key">Entity identifier.</param>
    public NotFoundException(string entityName, object key)
        : base($"Entity {entityName} (Id: {key}) was not found.", 404, "SYSTEM.NOT_FOUND")
    {
    }
}
