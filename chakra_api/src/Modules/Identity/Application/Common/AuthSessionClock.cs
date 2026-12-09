namespace Identity.Application.Common;

/// <summary>
/// 认证会话单调时间戳生成器（确保并发或同毫秒内的签发与吊销严格可比较）
/// </summary>
public static class AuthSessionClock
{
    private static long _lastTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>
    /// 生成严格单调递增的毫秒级认证时间戳
    /// </summary>
    /// <returns>递增的毫秒时间戳</returns>
    public static long NextTimestamp()
    {
        while (true)
        {
            var previous = Volatile.Read(ref _lastTimestampMs);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var next = now > previous ? now : previous + 1;

            if (Interlocked.CompareExchange(ref _lastTimestampMs, next, previous) == previous)
            {
                return next;
            }
        }
    }
}
