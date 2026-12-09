namespace Chakra.BuildingBlocks.Core.Application.Results;

/// <summary>
/// Represents the outcome of an application-layer operation without a payload.
/// </summary>
public class Result
{
    /// <summary>
    /// Indicates whether the operation succeeded.
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// Indicates whether the operation failed.
    /// </summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    /// Machine-readable error code when failed.
    /// </summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Human-readable error message when failed.
    /// </summary>
    public string? ErrorMessage { get; }

    /// <summary>
    /// Failure category used for transport mapping.
    /// </summary>
    public ErrorType ErrorType { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Result"/> class.
    /// </summary>
    /// <param name="isSuccess">Success flag.</param>
    /// <param name="errorType">Error classification.</param>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="errorMessage">Human-readable error message.</param>
    protected Result(bool isSuccess, ErrorType errorType, string? errorCode, string? errorMessage)
    {
        if (isSuccess && errorType != ErrorType.None)
        {
            throw new ArgumentException("A successful result cannot specify an error type.", nameof(errorType));
        }

        if (!isSuccess && errorType == ErrorType.None)
        {
            throw new ArgumentException("A failed result must specify an error type.", nameof(errorType));
        }

        IsSuccess = isSuccess;
        ErrorType = errorType;
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    /// <returns>Successful <see cref="Result"/>.</returns>
    public static Result Success() => new(true, ErrorType.None, null, null);

    /// <summary>
    /// Creates a successful typed result.
    /// </summary>
    /// <typeparam name="T">Payload type.</typeparam>
    /// <param name="value">Result value.</param>
    /// <returns>Successful <see cref="Result{T}"/>.</returns>
    public static Result<T> Success<T>(T value) => new(value, true, ErrorType.None, null, null);

    /// <summary>
    /// Creates a general business failure result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result"/>.</returns>
    public static Result Failure(string errorCode, string message) => new(false, ErrorType.Failure, errorCode, message);

    /// <summary>
    /// Creates a validation failure result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result"/>.</returns>
    public static Result Validation(string errorCode, string message) => new(false, ErrorType.Validation, errorCode, message);

    /// <summary>
    /// Creates a not-found failure result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result"/>.</returns>
    public static Result NotFound(string errorCode, string message) => new(false, ErrorType.NotFound, errorCode, message);

    /// <summary>
    /// Creates a conflict failure result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result"/>.</returns>
    public static Result Conflict(string errorCode, string message) => new(false, ErrorType.Conflict, errorCode, message);

    /// <summary>
    /// Creates a forbidden failure result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result"/>.</returns>
    public static Result Forbidden(string errorCode, string message) => new(false, ErrorType.Forbidden, errorCode, message);

    /// <summary>
    /// Creates an unauthorized failure result.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="message">Human-readable error message.</param>
    /// <returns>Failed <see cref="Result"/>.</returns>
    public static Result Unauthorized(string errorCode, string message) => new(false, ErrorType.Unauthorized, errorCode, message);
}
