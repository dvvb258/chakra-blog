using Yitter.IdGenerator;

namespace Chakra.BuildingBlocks.Core.Domain;

/// <summary>
/// Thread-safe 53-bit JavaScript-safe Snowflake ID generator. Must be initialized once at application startup.
/// Uses 5-bit worker IDs (0..31) and 6-bit sequence counters (64 IDs/ms per node), keeping generated values
/// within IEEE-754 double safe integer bounds (<see cref="MaxJsSafeInteger"/>) until ~2164.
/// </summary>
public static class SnowflakeIdGenerator
{
    /// <summary>
    /// Maximum integer exactly representable as a JavaScript <c>Number</c> (<c>2^53 - 1</c>).
    /// </summary>
    public const long MaxJsSafeInteger = 9_007_199_254_740_991L;

    /// <summary>
    /// Maximum supported worker ID under 5-bit addressing.
    /// </summary>
    public const ushort MaxWorkerId = 31;

    private static volatile bool _isInitialized;
    private static ushort _initializedWorkerId;
    private static readonly Lock LockObj = new();

    /// <summary>
    /// Initializes the global Snowflake worker configuration once at application startup.
    /// </summary>
    /// <param name="workerId">Unique worker identifier for the current node (0..31).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="workerId"/> exceeds 5-bit range (0..31).</exception>
    /// <exception cref="InvalidOperationException">Thrown when re-initialized with a different <paramref name="workerId"/>.</exception>
    public static void Initialize(ushort workerId = 1)
    {
        if (workerId > MaxWorkerId)
        {
            throw new ArgumentOutOfRangeException(
                nameof(workerId),
                workerId,
                $"Snowflake WorkerId must be between 0 and {MaxWorkerId}.");
        }

        if (_isInitialized)
        {
            if (_initializedWorkerId != workerId)
            {
                throw new InvalidOperationException(
                    $"SnowflakeIdGenerator is already initialized with WorkerId {_initializedWorkerId} and cannot be re-initialized with {workerId}.");
            }

            return;
        }

        lock (LockObj)
        {
            if (_isInitialized)
            {
                if (_initializedWorkerId != workerId)
                {
                    throw new InvalidOperationException(
                        $"SnowflakeIdGenerator is already initialized with WorkerId {_initializedWorkerId} and cannot be re-initialized with {workerId}.");
                }

                return;
            }

            var options = new IdGeneratorOptions(workerId)
            {
                BaseTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                WorkerIdBitLength = 5,
                SeqBitLength = 6,
            };
            YitIdHelper.SetIdGenerator(options);
            _initializedWorkerId = workerId;
            _isInitialized = true;
        }
    }

    /// <summary>
    /// Generates the next unique 53-bit Snowflake ID.
    /// </summary>
    /// <returns>A positive 64-bit identifier within <see cref="MaxJsSafeInteger"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when called before <see cref="Initialize"/>.</exception>
    public static long NextId()
    {
        if (!_isInitialized)
        {
            throw new InvalidOperationException(
                "SnowflakeIdGenerator must be initialized at application startup before generating IDs.");
        }

        return YitIdHelper.NextId();
    }
}
