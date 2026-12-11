using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Chakra.BuildingBlocks.Infrastructure.Caching;

/// <summary>
/// In-process <see cref="ICacheService"/> backed by <see cref="IMemoryCache"/>
/// with striped locking for stampede protection, null-sentinel caching, and atomic <see cref="TrySetAsync{T}"/>.
/// </summary>
public sealed class MemoryCacheService : ICacheService
{
    private const int LockStripeCount = 256;
    private static readonly object NullSentinel = new();

    private readonly IMemoryCache _memoryCache;
    private readonly TimeSpan _defaultExpiration;
    private readonly SemaphoreSlim[] _stripes;

    /// <summary>
    /// Initializes a new instance of the <see cref="MemoryCacheService"/> class.
    /// </summary>
    /// <param name="memoryCache">In-memory cache instance.</param>
    /// <param name="options">Redis/cache configuration options.</param>
    public MemoryCacheService(IMemoryCache memoryCache, IOptions<RedisOptions> options)
    {
        _memoryCache = memoryCache;
        _defaultExpiration = TimeSpan.FromMinutes(options.Value.DefaultExpirationMinutes);
        _stripes = Enumerable.Range(0, LockStripeCount)
            .Select(_ => new SemaphoreSlim(1, 1))
            .ToArray();
    }

    /// <inheritdoc />
    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(TryGetInternal<T>(key, out var typed) ? typed : default);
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

        if (TryGetInternal<T>(key, out var cached))
        {
            return cached!;
        }

        var stripe = GetStripe(key);
        await stripe.WaitAsync(cancellationToken);
        try
        {
            if (TryGetInternal<T>(key, out var rechecked))
            {
                return rechecked!;
            }

            var value = await factory(cancellationToken);
            SetInternal(key, value, expiration);
            return value;
        }
        finally
        {
            stripe.Release();
        }
    }

    /// <inheritdoc />
    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        SetInternal(key, value, expiration);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<bool> TrySetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var stripe = GetStripe(key);
        await stripe.WaitAsync(cancellationToken);
        try
        {
            if (_memoryCache.TryGetValue(key, out _))
            {
                return false;
            }

            SetInternal(key, value, expiration);
            return true;
        }
        finally
        {
            stripe.Release();
        }
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        _memoryCache.Remove(key);
        return Task.CompletedTask;
    }

    private bool TryGetInternal<T>(string key, out T? value)
    {
        if (!_memoryCache.TryGetValue(key, out var raw))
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

    private void SetInternal<T>(string key, T value, TimeSpan? expiration)
    {
        var ttl = expiration ?? _defaultExpiration;
        object payload = value is null ? NullSentinel : value;
        _memoryCache.Set(key, payload, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl,
        });
    }

    private SemaphoreSlim GetStripe(string key) =>
        _stripes[(uint)StringComparer.Ordinal.GetHashCode(key) % LockStripeCount];
}
