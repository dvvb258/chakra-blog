using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Dapper;
using Chakra.BuildingBlocks.Data.Outbox;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Chakra.Modules.Platform.Infrastructure.BackgroundJobs;

/// <summary>
/// Periodic retention cleanup job removing processed and expired dead-letter messages from <c>platform.outbox_messages</c>
/// in bounded batches under a distributed advisory lock.
/// </summary>
public sealed class OutboxCleanupHostedService : BackgroundService
{
    private const string CleanupLockKey = "platform:outbox_messages:cleanup";
    private const int DeleteBatchSize = 5000;
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(6);

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IDistributedLock _distributedLock;
    private readonly TimeProvider _timeProvider;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxCleanupHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxCleanupHostedService"/> class.
    /// </summary>
    /// <param name="connectionFactory">Dapper connection factory.</param>
    /// <param name="distributedLock">Distributed lock preventing concurrent multi-replica cleanup.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="options">Outbox retention options.</param>
    /// <param name="logger">Logger instance.</param>
    public OutboxCleanupHostedService(
        IDbConnectionFactory connectionFactory,
        IDistributedLock distributedLock,
        TimeProvider timeProvider,
        IOptions<OutboxOptions> options,
        ILogger<OutboxCleanupHostedService> logger)
    {
        _connectionFactory = connectionFactory;
        _distributedLock = distributedLock;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunSafeCleanupAsync(stoppingToken);

        using var timer = new PeriodicTimer(CleanupInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunSafeCleanupAsync(stoppingToken);
        }
    }

    private async Task RunSafeCleanupAsync(CancellationToken stoppingToken)
    {
        try
        {
            await CleanupOnceAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Processed outbox retention cleanup failed.");
        }
    }

    internal async Task<int> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        await using var lockHandle = await _distributedLock.TryAcquireAsync(CleanupLockKey, cancellationToken);
        if (lockHandle is null)
        {
            return 0;
        }

        var utcNow = _timeProvider.GetUtcNow();
        var processedCutoffUtc = utcNow.AddDays(-_options.ProcessedRetentionDays);
        var deadLetterCutoffUtc = utcNow.AddDays(-_options.DeadLetterRetentionDays);

        const string processedSql = """
            DELETE FROM platform.outbox_messages
            WHERE ctid IN (
                SELECT ctid
                FROM platform.outbox_messages
                WHERE status = 'Processed' AND processed_at < @cutoffUtc
                LIMIT @batchSize
            );
            """;

        const string deadLetterSql = """
            DELETE FROM platform.outbox_messages
            WHERE ctid IN (
                SELECT ctid
                FROM platform.outbox_messages
                WHERE status = 'DeadLetter' AND occurred_at < @cutoffUtc
                LIMIT @batchSize
            );
            """;

        var deletedProcessed = await BatchedCleanupHelper.DeleteInBatchesAsync(
            _connectionFactory,
            processedSql,
            new { cutoffUtc = processedCutoffUtc, batchSize = DeleteBatchSize },
            DeleteBatchSize,
            cancellationToken);

        var deletedDeadLetter = await BatchedCleanupHelper.DeleteInBatchesAsync(
            _connectionFactory,
            deadLetterSql,
            new { cutoffUtc = deadLetterCutoffUtc, batchSize = DeleteBatchSize },
            DeleteBatchSize,
            cancellationToken);

        var totalDeleted = deletedProcessed + deletedDeadLetter;
        if (totalDeleted > 0)
        {
            _logger.LogInformation(
                "Cleaned up {ProcessedCount} processed and {DeadLetterCount} expired dead-letter outbox messages.",
                deletedProcessed,
                deletedDeadLetter);
        }

        return totalDeleted;
    }
}
