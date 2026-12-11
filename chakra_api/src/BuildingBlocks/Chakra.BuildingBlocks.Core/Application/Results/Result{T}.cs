namespace Chakra.BuildingBlocks.Core.Application.Results;

/// <summary>
/// Represents the outcome of an application-layer operation carrying a typed payload.
/// </summary>
/// <typeparam name="T">Payload type.</typeparam>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    /// <summary>
    /// Payload value when the operation succeeded.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when accessed on a failed result.</exception>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot access Value of a failed Result.");

    /// <summary>
    /// Initializes a new instance of the <see cref="Result{T}"/> class.
    /// </summary>
    /// <param name="value">Payload value.</param>
    /// <param name="isSuccess">Success flag.</param>
    /// <param name="errorType">Error classification.</param>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="errorMessage">Human-readable error message.</param>
    internal Result(T? value, bool isSuccess, ErrorType errorType, string? errorCode, string? errorMessage)
        : base(isSuccess, errorType, errorCode, errorMessage)
    {
        _value = value;
    }

    /// <summary>
    /// Implicitly wraps a value into a successful <see cref="Result{T}"/>.
    /// </summary>
    /// <param name="value">Payload value.</param>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>
    /// Creates a general business failure typed result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static new Result<T> Failure(string errorCode, string message) => new(default, false, ErrorType.Failure, errorCode, message);

    /// <summary>
    /// Creates a validation failure typed result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static new Result<T> Validation(string errorCode, string message) => new(default, false, ErrorType.Validation, errorCode, message);

    /// <summary>
    /// Creates a not-found failure typed result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static new Result<T> NotFound(string errorCode, string message) => new(default, false, ErrorType.NotFound, errorCode, message);

    /// <summary>
    /// Creates a conflict failure typed result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static new Result<T> Conflict(string errorCode, string message) => new(default, false, ErrorType.Conflict, errorCode, message);

    /// <summary>
    /// Creates a forbidden failure typed result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static new Result<T> Forbidden(string errorCode, string message) => new(default, false, ErrorType.Forbidden, errorCode, message);

    /// <summary>
    /// Creates an unauthorized failure typed result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static new Result<T> Unauthorized(string errorCode, string message) => new(default, false, ErrorType.Unauthorized, errorCode, message);

    /// <summary>
    /// Propagates a non-generic failed <see cref="Result"/> into a typed <see cref="Result{T}"/> while preserving its <see cref="Result.ErrorType"/>.
    /// </summary>
    /// <param name="failed">Failed result instance.</param>
    /// <returns>Failed <see cref="Result{T}"/>.</returns>
    public static Result<T> FromFailure(Result failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        if (failed.IsSuccess)
        {
            throw new ArgumentException("Cannot convert a successful result into a typed failure.", nameof(failed));
        }

        return new(default, false, failed.ErrorType, failed.ErrorCode, failed.ErrorMessage);
    }
}
