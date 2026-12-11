using System.Data.Common;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Dapper;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.Platform.Infrastructure.BackgroundJobs;

/// <summary>
/// Periodic retention cleanup job removing processed messages from <c>platform.outbox_messages</c>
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
    private readonly int _retentionDays;
    private readonly ILogger<OutboxCleanupHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxCleanupHostedService"/> class.
    /// </summary>
    /// <param name="connectionFactory">Dapper connection factory.</param>
    /// <param name="distributedLock">Distributed lock preventing concurrent multi-replica cleanup.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="logger">Logger instance.</param>
    public OutboxCleanupHostedService(
        IDbConnectionFactory connectionFactory,
        IDistributedLock distributedLock,
        TimeProvider timeProvider,
        IConfiguration configuration,
        ILogger<OutboxCleanupHostedService> logger)
    {
        _connectionFactory = connectionFactory;
        _distributedLock = distributedLock;
        _timeProvider = timeProvider;
        _retentionDays = Math.Max(1, configuration.GetValue("Platform:OutboxRetentionDays", 30));
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CleanupInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CleanupOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Processed outbox retention cleanup failed.");
            }
        }
    }

    internal async Task<int> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        await using var lockHandle = await _distributedLock.TryAcquireAsync(CleanupLockKey, cancellationToken);
        if (lockHandle is null)
        {
            return 0;
        }

        var cutoffUtc = _timeProvider.GetUtcNow().AddDays(-_retentionDays);
        const string sql = """
            DELETE FROM platform.outbox_messages
            WHERE ctid IN (
                SELECT ctid
                FROM platform.outbox_messages
                WHERE status = 'Processed' AND processed_at < @cutoffUtc
                LIMIT @batchSize
            );
            """;

        await using var connection = (DbConnection)_connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        var totalDeleted = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var deleted = await connection.ExecuteAsync(
                new CommandDefinition(
                    sql,
                    new { cutoffUtc, batchSize = DeleteBatchSize },
                    cancellationToken: cancellationToken));

            totalDeleted += deleted;
            if (deleted < DeleteBatchSize)
            {
                break;
            }
        }

        if (totalDeleted > 0)
        {
            _logger.LogInformation(
                "Cleaned up {DeletedCount} processed outbox messages older than {CutoffUtc:O}.",
                totalDeleted,
                cutoffUtc);
        }

        return totalDeleted;
    }
}
