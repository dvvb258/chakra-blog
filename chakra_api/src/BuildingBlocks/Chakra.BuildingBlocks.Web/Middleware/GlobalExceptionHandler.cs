using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Web.Identity;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chakra.BuildingBlocks.Web.Middleware;

/// <summary>
/// Global <see cref="IExceptionHandler"/> translating cross-cutting and unexpected exceptions
/// into standardized <see cref="ApiResult{T}"/> HTTP responses.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GlobalExceptionHandler"/> class.
    /// </summary>
    /// <param name="environment">Host environment used to hide stack/internal details outside development.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public GlobalExceptionHandler(
        IHostEnvironment environment,
        TimeProvider timeProvider,
        ILogger<GlobalExceptionHandler> logger)
    {
        _environment = environment;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = httpContext.Items[TraceContextMiddleware.TraceIdItemKey] as string
            ?? httpContext.TraceIdentifier;
        var utcNow = _timeProvider.GetUtcNow();

        var (statusCode, payload) = exception switch
        {
            ValidationException vex => (
                StatusCodes.Status422UnprocessableEntity,
                ApiResult<object?>.Fail(
                    vex.Message,
                    StatusCodes.Status422UnprocessableEntity,
                    traceId,
                    vex.ErrorCode,
                    vex.Errors,
                    utcNow)),

            ConcurrencyException cex => (
                StatusCodes.Status409Conflict,
                ApiResult<object?>.Fail(
                    cex.Message,
                    StatusCodes.Status409Conflict,
                    traceId,
                    cex.ErrorCode,
                    timestamp: utcNow)),

            ConflictException conflictEx => (
                StatusCodes.Status409Conflict,
                ApiResult<object?>.Fail(
                    conflictEx.Message,
                    StatusCodes.Status409Conflict,
                    traceId,
                    conflictEx.ErrorCode,
                    timestamp: utcNow)),

            DomainException dex => (
                dex.StatusCode,
                ApiResult<object?>.Fail(
                    dex.Message,
                    dex.StatusCode,
                    traceId,
                    dex.ErrorCode,
                    timestamp: utcNow)),

            _ => HandleUnhandledException(httpContext, exception, traceId, utcNow),
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(payload, cancellationToken);
        return true;
    }

    private (int StatusCode, ApiResult<object?> Payload) HandleUnhandledException(
        HttpContext httpContext,
        Exception exception,
        string traceId,
        DateTimeOffset utcNow)
    {
        _logger.LogError(
            exception,
            "Unhandled exception for {Method} {Path} (TraceId: {TraceId}).",
            httpContext.Request.Method,
            httpContext.Request.Path.Value,
            traceId);

        var auditLogQueue = httpContext.RequestServices.GetService<IAuditLogQueue>();
        if (auditLogQueue is not null
            && !httpContext.Items.ContainsKey(HttpRequestContext.AuditLogRecordedItemKey))
        {
            var currentUser = httpContext.RequestServices.GetService<ICurrentUser>();
            auditLogQueue.TryEnqueue(new AuditLogEntry(
                ActionName: $"{httpContext.Request.Method} {httpContext.Request.Path.Value}",
                UserId: currentUser?.IsAuthenticated == true ? currentUser.UserId : null,
                Username: currentUser?.IsAuthenticated == true ? currentUser.Username : null,
                IsSuccess: false,
                ErrorCode: "SYSTEM.INTERNAL_ERROR",
                DurationMs: 0,
                OccurredAt: utcNow,
                TraceId: traceId,
                Resource: httpContext.Request.Path.Value,
                IpAddress: httpContext.Connection.RemoteIpAddress?.ToString(),
                Details: exception.ToString(),
                ErrorMessage: exception.Message));
        }

        var message = _environment.IsDevelopment()
            ? exception.Message
            : "An unexpected internal error occurred.";

        return (
            StatusCodes.Status500InternalServerError,
            ApiResult<object?>.Error(
                message,
                StatusCodes.Status500InternalServerError,
                traceId,
                "SYSTEM.INTERNAL_ERROR",
                utcNow));
    }
}
