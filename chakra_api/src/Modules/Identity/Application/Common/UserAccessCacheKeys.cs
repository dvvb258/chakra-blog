using Microsoft.Extensions.Caching.Memory;

namespace Identity.Application.Common;

/// <summary>
/// 用户访问校验缓存与实时会话失效键管理
/// </summary>
public static class UserAccessCacheKeys
{
    /// <summary>
    /// 令牌签发时间戳 Claim 名称
    /// </summary>
    public const string IssuedTimestampClaim = "auth_ts";

    /// <summary>
    /// 用户权限校验缓存世代号键
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <returns>缓存键</returns>
    public static string EpochKey(long userId) => $"user_access_epoch:{userId}";

    /// <summary>
    /// 用户允许访问令牌的最早签发时间戳键
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <returns>缓存键</returns>
    public static string MinTimestampKey(long userId) => $"user_token_min_ts:{userId}";

    /// <summary>
    /// 立即失效指定用户的访问校验缓存，并拒收此前签发的全部 AccessToken
    /// </summary>
    /// <param name="cache">内存缓存实例</param>
    /// <param name="userId">目标用户 ID</param>
    /// <param name="retention">撤销水位缓存保留时长</param>
    /// <returns>本次生效的吊销时间戳</returns>
    public static long InvalidateUserSession(IMemoryCache cache, long userId, TimeSpan? retention = null)
    {
        ArgumentNullException.ThrowIfNull(cache);

        var revokedTs = AuthSessionClock.NextTimestamp();
        var effectiveRetention = retention is { TotalMinutes: > 1 }
            ? retention.Value
            : TimeSpan.FromHours(4);

        cache.Set(EpochKey(userId), revokedTs, effectiveRetention);
        cache.Set(MinTimestampKey(userId), revokedTs, effectiveRetention);
        return revokedTs;
    }
}
