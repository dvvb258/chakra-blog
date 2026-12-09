namespace SharedKernel.Application.Exceptions;

/// <summary>
/// Exception thrown on optimistic concurrency version conflicts.
/// </summary>
public class ConcurrencyException : BusinessException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConcurrencyException"/> class.
    /// </summary>
    /// <param name="message">Conflict message.</param>
    public ConcurrencyException(string message = "The resource was modified by another request. Please refresh and retry.")
        : base(message, 409, "SYSTEM.CONCURRENCY_CONFLICT")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConcurrencyException"/> class for a specific entity.
    /// </summary>
    /// <param name="entityName">Entity name.</param>
    /// <param name="key">Entity identifier.</param>
    public ConcurrencyException(string entityName, object key)
        : base($"Entity {entityName} (Id: {key}) was modified by another request. Please refresh and retry.", 409, "SYSTEM.CONCURRENCY_CONFLICT")
    {
    }
}
