using Chakra.Modules.Logging.Domain.Entities;
using Chakra.Modules.Logging.Infrastructure.Persistence;
using Chakra.Modules.Logging.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.Logging.Infrastructure.BackgroundJobs;

/// <summary>
/// Background worker draining <see cref="ChannelAuditLogQueue"/> in batches into <c>logging.audit_logs</c>,
/// retrying transient persistence errors briefly and flushing remaining entries gracefully on shutdown.
/// </summary>
public sealed class AuditLogWriterHostedService : BackgroundService
{
    private const int MaxBatchSize = 100;
    private const int MaxPersistenceAttempts = 3;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(1);

    private readonly ChannelAuditLogQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuditLogWriterHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLogWriterHostedService"/> class.
    /// </summary>
    /// <param name="queue">Bounded audit log channel queue.</param>
    /// <param name="scopeFactory">Scope factory for resolving <see cref="LoggingDbContext"/>.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public AuditLogWriterHostedService(
        ChannelAuditLogQueue queue,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<AuditLogWriterHostedService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FlushInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await DrainQueueAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown draining is handled in StopAsync after completing the writer.
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Complete();
        await base.StopAsync(cancellationToken);

        // Drain any residual entries queued prior to completion.
        await DrainQueueAsync(cancellationToken);
    }

    internal async Task<int> DrainQueueAsync(CancellationToken cancellationToken)
    {
        var totalWritten = 0;
        var batch = new List<AuditLog>(MaxBatchSize);

        while (_queue.Reader.TryRead(out var entry))
        {
            batch.Add(AuditLog.FromEntry(entry));
            if (batch.Count >= MaxBatchSize)
            {
                totalWritten += await PersistBatchAsync(batch, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            totalWritten += await PersistBatchAsync(batch, cancellationToken);
        }

        return totalWritten;
    }

    private async Task<int> PersistBatchAsync(List<AuditLog> batch, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxPersistenceAttempts; attempt++)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<LoggingDbContext>();
                dbContext.AuditLogs.AddRange(batch);
                await dbContext.SaveChangesAsync(cancellationToken);
                return batch.Count;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (attempt < MaxPersistenceAttempts)
            {
                _logger.LogWarning(
                    ex,
                    "Transient error persisting audit log batch (attempt {Attempt}/{MaxAttempts}); retrying.",
                    attempt,
                    MaxPersistenceAttempts);

                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), _timeProvider, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to persist batch of {Count} audit log entries after {Attempts} attempts. Fallback summary: {@FallbackEntries}",
                    batch.Count,
                    MaxPersistenceAttempts,
                    batch.Select(x => new { x.TraceId, x.Action, x.UserId, x.IsSuccess, x.ErrorCode, x.OccurredAt }));
                return 0;
            }
        }

        return 0;
    }
}
