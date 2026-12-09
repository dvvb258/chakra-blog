namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Lightweight distributed lock abstraction protecting migrations and scheduled background jobs across replicas.
/// </summary>
public interface IDistributedLock
{
    /// <summary>
    /// Attempts to acquire a named lock without waiting indefinitely.
    /// Disposing the returned handle releases the lock.
    /// </summary>
    /// <param name="resourceKey">Unique logical lock key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An <see cref="IAsyncDisposable"/> lock handle if acquired; otherwise <c>null</c>.</returns>
    Task<IAsyncDisposable?> TryAcquireAsync(string resourceKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Acquires a named lock, waiting until it becomes available or <paramref name="timeout"/> elapses.
    /// </summary>
    /// <param name="resourceKey">Unique logical lock key.</param>
    /// <param name="timeout">Maximum wait duration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An <see cref="IAsyncDisposable"/> lock handle.</returns>
    Task<IAsyncDisposable> AcquireAsync(
        string resourceKey,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
