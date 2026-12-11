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
using Microsoft.Extensions.Options;

namespace Chakra.Modules.Platform.Infrastructure.BackgroundJobs;

/// <summary>
/// Background worker processing <c>platform.outbox_messages</c> using a per-message fenced short-transaction lease model:
/// 1) Reclaim expired leases (incrementing retry_count) and claim a single pending message with <c>FOR UPDATE SKIP LOCKED</c>;
/// 2) Publish the integration event outside database locks (releasing the lease promptly on shutdown cancellation);
/// 3) Record completion, exponential backoff retry, or dead-letter status fenced by <c>lease_token</c>.
/// </summary>
public sealed class OutboxProcessorHostedService : BackgroundService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IntegrationEventRegistry _eventRegistry;
    private readonly OutboxWakeupChannel _wakeupChannel;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxProcessorHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxProcessorHostedService"/> class.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory for resolving scoped event handlers.</param>
    /// <param name="connectionFactory">Dapper database connection factory.</param>
    /// <param name="eventRegistry">Stable integration event contract registry.</param>
    /// <param name="wakeupChannel">Post-commit wakeup signal channel.</param>
    /// <param name="options">Outbox leasing and retry options.</param>
    /// <param name="logger">Logger instance.</param>
    public OutboxProcessorHostedService(
        IServiceScopeFactory scopeFactory,
        IDbConnectionFactory connectionFactory,
        IntegrationEventRegistry eventRegistry,
        OutboxWakeupChannel wakeupChannel,
        IOptions<OutboxOptions> options,
        ILogger<OutboxProcessorHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _connectionFactory = connectionFactory;
        _eventRegistry = eventRegistry;
        _wakeupChannel = wakeupChannel;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DrainAvailableMessagesAsync(stoppingToken);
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
        var processed = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var handled = await ProcessNextMessageAsync(cancellationToken);
            if (!handled)
            {
                break;
            }

            processed++;
        }

        return processed;
    }

    private async Task DrainAvailableMessagesAsync(CancellationToken cancellationToken)
    {
        while (_wakeupChannel.Reader.TryRead(out _))
        {
        }

        await ProcessSingleBatchAsync(cancellationToken);
    }

    private async Task WaitForWakeupOrTimeoutAsync(CancellationToken stoppingToken)
    {
        using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        delayCts.CancelAfter(TimeSpan.FromSeconds(_options.PollIntervalSeconds));

        try
        {
            await _wakeupChannel.Reader.WaitToReadAsync(delayCts.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // Fallback poll interval elapsed cleanly.
        }
    }

    private async Task<bool> ProcessNextMessageAsync(CancellationToken cancellationToken)
    {
        var row = await ClaimNextAsync(cancellationToken);
        if (row is null)
        {
            return false;
        }

        try
        {
            var eventType = _eventRegistry.ResolveType(row.EventName)
                ?? throw new InvalidOperationException($"Unregistered outbox event contract '{row.EventName}'.");

            var integrationEvent = JsonSerializer.Deserialize(row.Payload, eventType, SerializerOptions) as IIntegrationEvent
                ?? throw new InvalidOperationException($"Failed to deserialize outbox message {row.Id} ({row.EventName}).");

            await using var scope = _scopeFactory.CreateAsyncScope();
            var publisher = scope.ServiceProvider.GetRequiredService<IPublisher>();
            await publisher.Publish(integrationEvent, cancellationToken);

            await MarkProcessedAsync(row.Id, row.LeaseToken, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await ReleaseLeaseOnShutdownAsync(row.Id, row.LeaseToken);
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

        return true;
    }

    private async Task<ClaimedOutboxRow?> ClaimNextAsync(CancellationToken cancellationToken)
    {
        var leaseToken = Guid.NewGuid();
        var leaseDuration = TimeSpan.FromSeconds(_options.LeaseSeconds);

        const string reclaimSql = """
            UPDATE platform.outbox_messages
            SET status = CASE WHEN retry_count + 1 >= @maxRetries THEN 'DeadLetter' ELSE 'Pending' END,
                retry_count = retry_count + 1,
                locked_until = NULL,
                lease_token = NULL,
                next_retry_at = CASE WHEN retry_count + 1 >= @maxRetries THEN next_retry_at ELSE now() + interval '5 seconds' END,
                last_error = COALESCE(last_error, 'Worker lease expired before completion.')
            WHERE status = 'Processing' AND locked_until < now();
            """;

        const string claimSql = """
            WITH claimed AS (
                SELECT id
                FROM platform.outbox_messages
                WHERE status = 'Pending' AND next_retry_at <= now()
                ORDER BY occurred_at, id
                LIMIT 1
                FOR UPDATE SKIP LOCKED
            )
            UPDATE platform.outbox_messages AS m
            SET status = 'Processing',
                locked_until = now() + @leaseDuration,
                lease_token = @leaseToken
            FROM claimed
            WHERE m.id = claimed.id
            RETURNING m.id, m.event_name, m.payload, m.retry_count, m.lease_token;
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(reclaimSql, new { maxRetries = _options.MaxRetries }, transaction, cancellationToken: cancellationToken));

        var row = await connection.QuerySingleOrDefaultAsync<ClaimedOutboxRow>(
            new CommandDefinition(
                claimSql,
                new { leaseDuration, leaseToken },
                transaction,
                cancellationToken: cancellationToken));

        await transaction.CommitAsync(cancellationToken);
        return row;
    }

    private async Task ReleaseLeaseOnShutdownAsync(long id, Guid leaseToken)
    {
        const string sql = """
            UPDATE platform.outbox_messages
            SET status = 'Pending',
                locked_until = NULL,
                lease_token = NULL
            WHERE id = @id AND lease_token = @leaseToken AND status = 'Processing';
            """;

        try
        {
            await using var connection = (DbConnection)_connectionFactory.CreateConnection();
            await connection.OpenAsync(CancellationToken.None);
            await connection.ExecuteAsync(
                new CommandDefinition(sql, new { id, leaseToken }, cancellationToken: CancellationToken.None));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not release lease for outbox message {MessageId} during shutdown.", id);
        }
    }

    private async Task MarkProcessedAsync(long id, Guid leaseToken, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE platform.outbox_messages
            SET status = 'Processed',
                processed_at = now(),
                locked_until = NULL,
                lease_token = NULL,
                last_error = NULL
            WHERE id = @id AND lease_token = @leaseToken AND status = 'Processing';
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        var updated = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new { id, leaseToken },
                cancellationToken: cancellationToken));

        if (updated == 0)
        {
            _logger.LogWarning(
                "Skipped marking outbox message {MessageId} as Processed because lease token {LeaseToken} is no longer active.",
                id,
                leaseToken);
        }
    }

    private async Task MarkFailedAsync(ClaimedOutboxRow row, Exception exception, CancellationToken cancellationToken)
    {
        var nextRetryCount = row.RetryCount + 1;
        var isDeadLetter = nextRetryCount >= _options.MaxRetries;
        var backoffSeconds = Math.Min(3600, Math.Pow(2, nextRetryCount) * 5);

        var errorText = exception.ToString();
        if (errorText.Length > 2000)
        {
            errorText = errorText[..2000];
        }

        const string sql = """
            UPDATE platform.outbox_messages
            SET status = @status,
                retry_count = @retryCount,
                next_retry_at = now() + @backoffInterval,
                locked_until = NULL,
                lease_token = NULL,
                last_error = @lastError
            WHERE id = @id AND lease_token = @leaseToken AND status = 'Processing';
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    id = row.Id,
                    leaseToken = row.LeaseToken,
                    status = isDeadLetter ? OutboxStatus.DeadLetter.ToString() : OutboxStatus.Pending.ToString(),
                    retryCount = nextRetryCount,
                    backoffInterval = TimeSpan.FromSeconds(backoffSeconds),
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

        public Guid LeaseToken { get; init; }
    }
}
