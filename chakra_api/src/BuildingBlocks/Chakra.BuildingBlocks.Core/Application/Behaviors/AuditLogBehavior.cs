using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Attributes;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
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

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLogBehavior{TRequest, TResponse}"/> class.
    /// </summary>
    /// <param name="currentUser">Current user accessor.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="auditLogQueue">Optional non-blocking audit log queue.</param>
    public AuditLogBehavior(
        ICurrentUser currentUser,
        TimeProvider timeProvider,
        IAuditLogQueue? auditLogQueue = null)
    {
        _currentUser = currentUser;
        _timeProvider = timeProvider;
        _auditLogQueue = auditLogQueue;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var auditAttr = typeof(TRequest).GetCustomAttribute<AuditLogAttribute>();
        var shouldAudit = request is ICommandMarker || auditAttr is not null;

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
            var errorCode = response is Result r && r.IsFailure ? r.ErrorCode : null;

            _auditLogQueue.TryEnqueue(new AuditLogEntry(
                ActionName: actionName,
                UserId: _currentUser.IsAuthenticated ? _currentUser.UserId : null,
                Username: _currentUser.IsAuthenticated ? _currentUser.Username : null,
                IsSuccess: isSuccess,
                ErrorCode: errorCode,
                DurationMs: elapsedMs,
                OccurredAt: occurredAt));

            return response;
        }
        catch (Exception ex)
        {
            var elapsedMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

            _auditLogQueue.TryEnqueue(new AuditLogEntry(
                ActionName: actionName,
                UserId: _currentUser.IsAuthenticated ? _currentUser.UserId : null,
                Username: _currentUser.IsAuthenticated ? _currentUser.Username : null,
                IsSuccess: false,
                ErrorCode: ex.GetType().Name,
                DurationMs: elapsedMs,
                OccurredAt: occurredAt));

            throw;
        }
    }
}
