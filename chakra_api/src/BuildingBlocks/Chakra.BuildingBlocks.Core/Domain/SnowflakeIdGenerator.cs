using Yitter.IdGenerator;

namespace Chakra.BuildingBlocks.Core.Domain;

/// <summary>
/// Thread-safe 64-bit Snowflake ID generator. Must be initialized once at application startup.
/// </summary>
public static class SnowflakeIdGenerator
{
    private static volatile bool _isInitialized;
    private static readonly Lock LockObj = new();

    /// <summary>
    /// Initializes the global Snowflake worker configuration once at application startup.
    /// </summary>
    /// <param name="workerId">Unique worker identifier for the current node (0..15).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="workerId"/> exceeds 4-bit range (0..15).</exception>
    public static void Initialize(ushort workerId = 1)
    {
        if (workerId > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(workerId), workerId, "Snowflake WorkerId must be between 0 and 15.");
        }

        if (_isInitialized)
        {
            return;
        }

        lock (LockObj)
        {
            if (_isInitialized)
            {
                return;
            }

            var options = new IdGeneratorOptions(workerId)
            {
                BaseTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                WorkerIdBitLength = 4,
                SeqBitLength = 8,
            };
            YitIdHelper.SetIdGenerator(options);
            _isInitialized = true;
        }
    }

    /// <summary>
    /// Generates the next unique 64-bit Snowflake ID.
    /// </summary>
    /// <returns>A positive 64-bit identifier.</returns>
    /// <exception cref="InvalidOperationException">Thrown when called before <see cref="Initialize"/>.</exception>
    public static long NextId()
    {
        if (!_isInitialized)
        {
            throw new InvalidOperationException("SnowflakeIdGenerator must be initialized at application startup before generating IDs.");
        }

        return YitIdHelper.NextId();
    }
}
