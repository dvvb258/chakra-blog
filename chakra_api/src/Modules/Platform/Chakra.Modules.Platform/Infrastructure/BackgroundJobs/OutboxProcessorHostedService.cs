using System.Data.Common;
using System.Text.Json;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Data.Dapper;
using Chakra.BuildingBlocks.Data.Outbox;
using Dapper;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.Platform.Infrastructure.BackgroundJobs;

/// <summary>
/// Background worker processing <c>platform.outbox_messages</c> using a three-phase short-transaction lease model:
/// 1) Claim a batch with <c>FOR UPDATE SKIP LOCKED</c> and commit lease immediately;
/// 2) Publish integration events outside database locks;
/// 3) Record completion, exponential backoff retry, or dead-letter status.
/// </summary>
public sealed class OutboxProcessorHostedService : BackgroundService
{
    private const int BatchSize = 20;
    private const int MaxRetries = 5;
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IntegrationEventRegistry _eventRegistry;
    private readonly OutboxWakeupChannel _wakeupChannel;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutboxProcessorHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxProcessorHostedService"/> class.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory for resolving scoped event handlers.</param>
    /// <param name="connectionFactory">Dapper database connection factory.</param>
    /// <param name="eventRegistry">Stable integration event contract registry.</param>
    /// <param name="wakeupChannel">Post-commit wakeup signal channel.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public OutboxProcessorHostedService(
        IServiceScopeFactory scopeFactory,
        IDbConnectionFactory connectionFactory,
        IntegrationEventRegistry eventRegistry,
        OutboxWakeupChannel wakeupChannel,
        TimeProvider timeProvider,
        ILogger<OutboxProcessorHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _connectionFactory = connectionFactory;
        _eventRegistry = eventRegistry;
        _wakeupChannel = wakeupChannel;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DrainAvailableBatchesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in OutboxProcessorHostedService loop.");
            }

            await WaitForWakeupOrTimeoutAsync(stoppingToken);
        }
    }

    internal async Task<int> ProcessSingleBatchAsync(CancellationToken cancellationToken)
    {
        var claimedRows = await ClaimBatchAsync(cancellationToken);
        if (claimedRows.Count == 0)
        {
            return 0;
        }

        foreach (var row in claimedRows)
        {
            await DispatchRowAsync(row, cancellationToken);
        }

        return claimedRows.Count;
    }

    private async Task DrainAvailableBatchesAsync(CancellationToken cancellationToken)
    {
        while (_wakeupChannel.Reader.TryRead(out _))
        {
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            var count = await ProcessSingleBatchAsync(cancellationToken);
            if (count < BatchSize)
            {
                break;
            }
        }
    }

    private async Task WaitForWakeupOrTimeoutAsync(CancellationToken stoppingToken)
    {
        using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        delayCts.CancelAfter(PollInterval);

        try
        {
            await _wakeupChannel.Reader.WaitToReadAsync(delayCts.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // Fallback poll interval elapsed cleanly.
        }
    }

    private async Task<List<ClaimedOutboxRow>> ClaimBatchAsync(CancellationToken cancellationToken)
    {
        var utcNow = _timeProvider.GetUtcNow();
        var lockedUntil = utcNow.Add(LeaseDuration);

        const string reclaimSql = """
            UPDATE platform.outbox_messages
            SET status = 'Pending', locked_until = NULL
            WHERE status = 'Processing' AND locked_until < @utcNow;
            """;

        const string claimSql = """
            WITH claimed AS (
                SELECT id
                FROM platform.outbox_messages
                WHERE status = 'Pending' AND next_retry_at <= @utcNow
                ORDER BY occurred_at, id
                LIMIT @batchSize
                FOR UPDATE SKIP LOCKED
            )
            UPDATE platform.outbox_messages AS m
            SET status = 'Processing', locked_until = @lockedUntil
            FROM claimed
            WHERE m.id = claimed.id
            RETURNING m.id, m.event_name, m.payload, m.retry_count;
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(reclaimSql, new { utcNow }, transaction, cancellationToken: cancellationToken));

        var rows = (await connection.QueryAsync<ClaimedOutboxRow>(
            new CommandDefinition(
                claimSql,
                new { utcNow, lockedUntil, batchSize = BatchSize },
                transaction,
                cancellationToken: cancellationToken))).ToList();

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    private async Task DispatchRowAsync(ClaimedOutboxRow row, CancellationToken cancellationToken)
    {
        try
        {
            var eventType = _eventRegistry.ResolveType(row.EventName)
                ?? throw new InvalidOperationException($"Unregistered outbox event contract '{row.EventName}'.");

            var integrationEvent = JsonSerializer.Deserialize(row.Payload, eventType, SerializerOptions) as IIntegrationEvent
                ?? throw new InvalidOperationException($"Failed to deserialize outbox message {row.Id} ({row.EventName}).");

            await using var scope = _scopeFactory.CreateAsyncScope();
            var publisher = scope.ServiceProvider.GetRequiredService<IPublisher>();
            await publisher.Publish(integrationEvent, cancellationToken);

            await MarkProcessedAsync(row.Id, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to dispatch outbox message {MessageId} ({EventName}), retry count {RetryCount}.",
                row.Id,
                row.EventName,
                row.RetryCount);

            await MarkFailedAsync(row, ex, cancellationToken);
        }
    }

    private async Task MarkProcessedAsync(long id, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE platform.outbox_messages
            SET status = 'Processed',
                processed_at = @utcNow,
                locked_until = NULL,
                last_error = NULL
            WHERE id = @id;
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new { id, utcNow = _timeProvider.GetUtcNow() },
                cancellationToken: cancellationToken));
    }

    private async Task MarkFailedAsync(ClaimedOutboxRow row, Exception exception, CancellationToken cancellationToken)
    {
        var nextRetryCount = row.RetryCount + 1;
        var isDeadLetter = nextRetryCount >= MaxRetries;
        var utcNow = _timeProvider.GetUtcNow();
        var backoffSeconds = Math.Min(3600, Math.Pow(2, nextRetryCount) * 5);
        var nextRetryAt = utcNow.AddSeconds(backoffSeconds);

        var errorText = exception.ToString();
        if (errorText.Length > 2000)
        {
            errorText = errorText[..2000];
        }

        const string sql = """
            UPDATE platform.outbox_messages
            SET status = @status,
                retry_count = @retryCount,
                next_retry_at = @nextRetryAt,
                locked_until = NULL,
                last_error = @lastError
            WHERE id = @id;
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    id = row.Id,
                    status = isDeadLetter ? OutboxStatus.DeadLetter.ToString() : OutboxStatus.Pending.ToString(),
                    retryCount = nextRetryCount,
                    nextRetryAt,
                    lastError = errorText,
                },
                cancellationToken: cancellationToken));
    }

    private sealed class ClaimedOutboxRow
    {
        public long Id { get; init; }

        public string EventName { get; init; } = string.Empty;

        public string Payload { get; init; } = string.Empty;

        public int RetryCount { get; init; }
    }
}
