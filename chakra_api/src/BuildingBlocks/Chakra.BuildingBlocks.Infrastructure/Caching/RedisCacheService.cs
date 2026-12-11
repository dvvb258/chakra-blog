using System.Text.Json;
using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Chakra.BuildingBlocks.Infrastructure.Caching;

/// <summary>
/// Two-level <see cref="ICacheService"/> combining a local <see cref="IMemoryCache"/> L1 cache,
/// Redis L2 distributed storage, Redis Pub/Sub cross-instance L1 invalidation backplane,
/// null-value caching, and atomic <c>SET NX</c> support via <see cref="TrySetAsync{T}"/>.
/// </summary>
public sealed class RedisCacheService : ICacheService, IDisposable
{
    private const int LockStripeCount = 256;
    private static readonly object NullSentinel = new();
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnectionMultiplexer _redis;
    private readonly IMemoryCache _localCache;
    private readonly RedisOptions _options;
    private readonly ILogger<RedisCacheService> _logger;
    private readonly RedisChannel _invalidationChannel;
    private readonly SemaphoreSlim[] _stripes;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="RedisCacheService"/> class.
    /// </summary>
    /// <param name="redis">Shared Redis connection multiplexer.</param>
    /// <param name="localCache">In-process L1 memory cache.</param>
    /// <param name="options">Redis configuration options.</param>
    /// <param name="logger">Logger instance.</param>
    public RedisCacheService(
        IConnectionMultiplexer redis,
        IMemoryCache localCache,
        IOptions<RedisOptions> options,
        ILogger<RedisCacheService> logger)
    {
        _redis = redis;
        _localCache = localCache;
        _options = options.Value;
        _logger = logger;
        _invalidationChannel = RedisChannel.Literal($"{_options.InstanceName}cache:invalidate");
        _stripes = Enumerable.Range(0, LockStripeCount)
            .Select(_ => new SemaphoreSlim(1, 1))
            .ToArray();

        try
        {
            _redis.GetSubscriber().Subscribe(_invalidationChannel, (_, message) =>
            {
                if (message.HasValue)
                {
                    _localCache.Remove(FormatKey(message.ToString()));
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to subscribe to Redis cache invalidation channel '{Channel}'.", _invalidationChannel);
        }
    }

    /// <inheritdoc />
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        var prefixedKey = FormatKey(key);
        if (TryGetLocal<T>(prefixedKey, out var localValue))
        {
            return localValue;
        }

        var (found, remoteValue, remainingTtl) = await TryGetRedisAsync<T>(prefixedKey);
        if (found)
        {
            SetLocal(prefixedKey, remoteValue, remainingTtl);
            return remoteValue;
        }

        return default;
    }

    /// <inheritdoc />
    public async Task<T> GetOrSetAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        var prefixedKey = FormatKey(key);
        if (TryGetLocal<T>(prefixedKey, out var localValue))
        {
            return localValue!;
        }

        var (found, remoteValue, remainingTtl) = await TryGetRedisAsync<T>(prefixedKey);
        if (found)
        {
            SetLocal(prefixedKey, remoteValue, remainingTtl ?? expiration);
            return remoteValue!;
        }

        var stripe = GetStripe(key);
        await stripe.WaitAsync(cancellationToken);
        try
        {
            if (TryGetLocal<T>(prefixedKey, out localValue))
            {
                return localValue!;
            }

            (found, remoteValue, remainingTtl) = await TryGetRedisAsync<T>(prefixedKey);
            if (found)
            {
                SetLocal(prefixedKey, remoteValue, remainingTtl ?? expiration);
                return remoteValue!;
            }

            var value = await factory(cancellationToken);
            await SetAsync(key, value, expiration, cancellationToken);
            return value;
        }
        finally
        {
            stripe.Release();
        }
    }

    /// <inheritdoc />
    public async Task<T> GetOrSetDistributedAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        var prefixedKey = FormatKey(key);
        var (found, remoteValue, _) = await TryGetRedisAsync<T>(prefixedKey);
        if (found)
        {
            return remoteValue!;
        }

        var stripe = GetStripe(key);
        await stripe.WaitAsync(cancellationToken);
        try
        {
            (found, remoteValue, _) = await TryGetRedisAsync<T>(prefixedKey);
            if (found)
            {
                return remoteValue!;
            }

            var value = await factory(cancellationToken);
            var ttl = ResolveExpiration(expiration);
            var json = JsonSerializer.Serialize(new CacheEnvelope<T>(value), SerializerOptions);
            await _redis.GetDatabase().StringSetAsync(prefixedKey, json, ttl);
            return value;
        }
        finally
        {
            stripe.Release();
        }
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        var prefixedKey = FormatKey(key);
        var ttl = ResolveExpiration(expiration);
        var json = JsonSerializer.Serialize(new CacheEnvelope<T>(value), SerializerOptions);

        await _redis.GetDatabase().StringSetAsync(prefixedKey, json, ttl);
        SetLocal(prefixedKey, value, ttl);
    }

    /// <inheritdoc />
    public async Task<bool> TrySetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        var prefixedKey = FormatKey(key);
        var ttl = ResolveExpiration(expiration);
        var json = JsonSerializer.Serialize(new CacheEnvelope<T>(value), SerializerOptions);

        // Atomic SET NX EX directly against Redis L2 so distributed callers never race on local L1 state.
        return await _redis.GetDatabase().StringSetAsync(prefixedKey, json, ttl, When.NotExists);
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        var prefixedKey = FormatKey(key);
        await _redis.GetDatabase().KeyDeleteAsync(prefixedKey);
        _localCache.Remove(prefixedKey);

        try
        {
            await _redis.GetSubscriber().PublishAsync(_invalidationChannel, key, CommandFlags.FireAndForget);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to broadcast L1 cache invalidation for key '{Key}'.", key);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _redis.GetSubscriber().Unsubscribe(_invalidationChannel);
        }
        catch
        {
            // Ignore shutdown unsubscribe failures.
        }
    }

    private bool TryGetLocal<T>(string prefixedKey, out T? value)
    {
        if (!_localCache.TryGetValue(prefixedKey, out var raw))
        {
            value = default;
            return false;
        }

        if (ReferenceEquals(raw, NullSentinel))
        {
            value = default;
            return true;
        }

        if (raw is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    private void SetLocal<T>(string prefixedKey, T? value, TimeSpan? expiration)
    {
        var maxLocal = TimeSpan.FromSeconds(_options.LocalCacheMaxSeconds);
        var requested = ResolveExpiration(expiration);
        var ttl = requested < maxLocal ? requested : maxLocal;
        object payload = value is null ? NullSentinel : value;

        _localCache.Set(prefixedKey, payload, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl,
        });
    }

    private async Task<(bool Found, T? Value, TimeSpan? Expiry)> TryGetRedisAsync<T>(string prefixedKey)
    {
        var result = await _redis.GetDatabase().StringGetWithExpiryAsync(prefixedKey);
        if (!result.Value.HasValue)
        {
            return (false, default, null);
        }

        var envelope = JsonSerializer.Deserialize<CacheEnvelope<T>>(result.Value.ToString(), SerializerOptions);
        return envelope is null ? (false, default, null) : (true, envelope.Value, result.Expiry);
    }

    private TimeSpan ResolveExpiration(TimeSpan? expiration) =>
        expiration ?? TimeSpan.FromMinutes(_options.DefaultExpirationMinutes);

    private string FormatKey(string key) => $"{_options.InstanceName}{key}";

    private SemaphoreSlim GetStripe(string key) =>
        _stripes[(uint)StringComparer.Ordinal.GetHashCode(key) % LockStripeCount];

    private sealed record CacheEnvelope<T>(T? Value);
}
