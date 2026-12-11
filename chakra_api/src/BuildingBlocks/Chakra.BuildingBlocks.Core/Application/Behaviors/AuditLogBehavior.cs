using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Attributes;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Exceptions;
using MediatR;

namespace Chakra.BuildingBlocks.Core.Application.Behaviors;

/// <summary>
/// MediatR pipeline behavior that records execution duration and outcome for commands
/// or requests decorated with <see cref="AuditLogAttribute"/> into <see cref="IAuditLogQueue"/>.
/// </summary>
/// <typeparam name="TRequest">Request type.</typeparam>
/// <typeparam name="TResponse">Response type.</typeparam>
public sealed class AuditLogBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _timeProvider;
    private readonly IAuditLogQueue? _auditLogQueue;
    private readonly IRequestContext? _requestContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLogBehavior{TRequest, TResponse}"/> class.
    /// </summary>
    /// <param name="currentUser">Current user accessor.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="auditLogQueue">Optional non-blocking audit log queue.</param>
    /// <param name="requestContext">Optional ambient request metadata accessor.</param>
    public AuditLogBehavior(
        ICurrentUser currentUser,
        TimeProvider timeProvider,
        IAuditLogQueue? auditLogQueue = null,
        IRequestContext? requestContext = null)
    {
        _currentUser = currentUser;
        _timeProvider = timeProvider;
        _auditLogQueue = auditLogQueue;
        _requestContext = requestContext;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var skipAttr = typeof(TRequest).GetCustomAttribute<SkipAuditLogAttribute>();
        var auditAttr = typeof(TRequest).GetCustomAttribute<AuditLogAttribute>();
        var shouldAudit = skipAttr is null && (request is ICommandMarker || auditAttr is not null);

        if (!shouldAudit || _auditLogQueue is null)
        {
            return await next();
        }

        var startTimestamp = _timeProvider.GetTimestamp();
        var occurredAt = _timeProvider.GetUtcNow();
        var actionName = auditAttr?.ActionName ?? typeof(TRequest).Name;

        try
        {
            var response = await next();
            var elapsedMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

            var isSuccess = response is not Result result || result.IsSuccess;
            var errorCode = response is Result { IsFailure: true } r ? r.ErrorCode : null;
            var errorMessage = response is Result { IsFailure: true } failed ? failed.ErrorMessage : null;

            _auditLogQueue.TryEnqueue(new AuditLogEntry(
                ActionName: actionName,
                UserId: _currentUser.IsAuthenticated ? _currentUser.UserId : null,
                Username: _currentUser.IsAuthenticated ? _currentUser.Username : null,
                IsSuccess: isSuccess,
                ErrorCode: errorCode,
                DurationMs: elapsedMs,
                OccurredAt: occurredAt,
                TraceId: _requestContext?.TraceId,
                Resource: _requestContext?.Resource,
                IpAddress: _requestContext?.IpAddress,
                ErrorMessage: errorMessage));

            return response;
        }
        catch (Exception ex)
        {
            var elapsedMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            var (errorCode, errorMessage, details) = MapExceptionDetails(ex);

            _auditLogQueue.TryEnqueue(new AuditLogEntry(
                ActionName: actionName,
                UserId: _currentUser.IsAuthenticated ? _currentUser.UserId : null,
                Username: _currentUser.IsAuthenticated ? _currentUser.Username : null,
                IsSuccess: false,
                ErrorCode: errorCode,
                DurationMs: elapsedMs,
                OccurredAt: occurredAt,
                TraceId: _requestContext?.TraceId,
                Resource: _requestContext?.Resource,
                IpAddress: _requestContext?.IpAddress,
                Details: details,
                ErrorMessage: errorMessage));

            _requestContext?.MarkAuditRecorded();
            throw;
        }
    }

    private static (string ErrorCode, string ErrorMessage, string? Details) MapExceptionDetails(Exception ex) =>
        ex switch
        {
            Exceptions.ValidationException vex => (vex.ErrorCode, vex.Message, null),
            ConflictException conflictEx => (conflictEx.ErrorCode, conflictEx.Message, null),
            ConcurrencyException cex => (cex.ErrorCode, cex.Message, null),
            DomainException dex => (dex.ErrorCode, dex.Message, null),
            _ => ("SYSTEM.INTERNAL_ERROR", ex.GetType().Name, AuditLogEntry.SanitizeExceptionDetails(ex)),
        };
}
