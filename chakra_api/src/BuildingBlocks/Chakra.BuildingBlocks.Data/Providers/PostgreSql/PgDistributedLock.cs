using System.Security.Cryptography;
using System.Text;
using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Chakra.BuildingBlocks.Data.Providers.PostgreSql;

/// <summary>
/// PostgreSQL session-level advisory lock implementation of <see cref="IDistributedLock"/>.
/// Holds the dedicated <see cref="NpgsqlConnection"/> open for the entire lock lifetime until disposed.
/// Note: Session-level advisory locks require direct PostgreSQL connections or session pooling
/// (incompatible with PgBouncer transaction pooling mode).
/// </summary>
public sealed class PgDistributedLock : IDistributedLock
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PgDistributedLock> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PgDistributedLock"/> class.
    /// </summary>
    /// <param name="dataSource">Shared PostgreSQL data source.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public PgDistributedLock(
        NpgsqlDataSource dataSource,
        TimeProvider timeProvider,
        ILogger<PgDistributedLock> logger)
    {
        _dataSource = dataSource;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IAsyncDisposable?> TryAcquireAsync(
        string resourceKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);

        var lockKey = ComputeDeterministicKey(resourceKey);
        var connection = await _dataSource.OpenConnectionAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT pg_try_advisory_lock(@key);";
            command.Parameters.AddWithValue("key", lockKey);

            var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
            if (!acquired)
            {
                await connection.DisposeAsync();
                return null;
            }

            return new PgDistributedLockHandle(connection, lockKey, resourceKey, _logger);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IAsyncDisposable> AcquireAsync(
        string resourceKey,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var deadline = _timeProvider.GetUtcNow().Add(timeout);

        while (true)
        {
            var handle = await TryAcquireAsync(resourceKey, cancellationToken);
            if (handle is not null)
            {
                return handle;
            }

            if (_timeProvider.GetUtcNow() >= deadline)
            {
                throw new TimeoutException($"Timed out after {timeout.TotalSeconds:F1}s waiting for distributed lock '{resourceKey}'.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), _timeProvider, cancellationToken);
        }
    }

    internal static long ComputeDeterministicKey(string resourceKey)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(resourceKey), hash);
        return BitConverter.ToInt64(hash[..8]);
    }

    private sealed class PgDistributedLockHandle : IAsyncDisposable
    {
        private readonly NpgsqlConnection _connection;
        private readonly long _lockKey;
        private readonly string _resourceKey;
        private readonly ILogger _logger;
        private int _disposed;

        public PgDistributedLockHandle(
            NpgsqlConnection connection,
            long lockKey,
            string resourceKey,
            ILogger logger)
        {
            _connection = connection;
            _lockKey = lockKey;
            _resourceKey = resourceKey;
            _logger = logger;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await using var command = _connection.CreateCommand();
                command.CommandText = "SELECT pg_advisory_unlock(@key);";
                command.Parameters.AddWithValue("key", _lockKey);
                await command.ExecuteScalarAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to explicitly unlock PostgreSQL advisory lock '{ResourceKey}' before closing connection.", _resourceKey);
            }
            finally
            {
                await _connection.DisposeAsync();
            }
        }
    }
}
