using Yitter.IdGenerator;

namespace SharedKernel.Domain;

/// <summary>
/// Thread-safe 64-bit Snowflake ID generator.
/// </summary>
public static class SnowflakeIdGenerator
{
    private static volatile bool _isInitialized;
    private static readonly object LockObj = new();

    /// <summary>
    /// Initializes the global Snowflake worker configuration once at application startup.
    /// </summary>
    /// <param name="workerId">Unique worker identifier for the current node.</param>
    public static void Initialize(ushort workerId = 1)
    {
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
    public static long NextId()
    {
        if (!_isInitialized)
        {
            Initialize();
        }

        return YitIdHelper.NextId();
    }
}
