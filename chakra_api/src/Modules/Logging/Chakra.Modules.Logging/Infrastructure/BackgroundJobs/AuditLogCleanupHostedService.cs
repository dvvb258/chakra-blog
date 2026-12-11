using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.Logging.Infrastructure.BackgroundJobs;

/// <summary>
/// Periodic retention cleanup job removing expired records from <c>logging.audit_logs</c>
/// under a distributed advisory lock so multi-replica deployments never execute overlapping cleanups.
/// </summary>
public sealed class AuditLogCleanupHostedService : BackgroundService
{
    private const string CleanupLockKey = "logging:audit_logs:cleanup";
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(6);

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IDistributedLock _distributedLock;
    private readonly TimeProvider _timeProvider;
    private readonly int _retentionDays;
    private readonly ILogger<AuditLogCleanupHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLogCleanupHostedService"/> class.
    /// </summary>
    /// <param name="connectionFactory">Dapper connection factory.</param>
    /// <param name="distributedLock">Distributed lock preventing concurrent multi-replica cleanup.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="logger">Logger instance.</param>
    public AuditLogCleanupHostedService(
        IDbConnectionFactory connectionFactory,
        IDistributedLock distributedLock,
        TimeProvider timeProvider,
        IConfiguration configuration,
        ILogger<AuditLogCleanupHostedService> logger)
    {
        _connectionFactory = connectionFactory;
        _distributedLock = distributedLock;
        _timeProvider = timeProvider;
        _retentionDays = Math.Max(1, configuration.GetValue("Logging:AuditRetentionDays", 90));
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
            _logger.LogError(ex, "Audit log retention cleanup failed.");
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
        const int deleteBatchSize = 5000;

        const string sql = """
            DELETE FROM logging.audit_logs
            WHERE ctid IN (
                SELECT ctid
                FROM logging.audit_logs
                WHERE occurred_at < @cutoffUtc
                LIMIT @batchSize
            );
            """;

        var totalDeleted = await BatchedCleanupHelper.DeleteInBatchesAsync(
            _connectionFactory,
            sql,
            new { cutoffUtc, batchSize = deleteBatchSize },
            deleteBatchSize,
            cancellationToken,
            LoggingModule.ConnectionName);

        if (totalDeleted > 0)
        {
            _logger.LogInformation(
                "Cleaned up {DeletedCount} audit logs older than {CutoffUtc:O}.",
                totalDeleted,
                cutoffUtc);
        }

        return totalDeleted;
    }
}
