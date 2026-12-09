namespace SharedKernel.Constants;

/// <summary>
/// 平台通用 Redis 键前缀约定（业务模块专属键应在各自模块内部定义）
/// </summary>
public static class RedisKeys
{
    /// <summary>
    /// 全局缓存键命名空间前缀
    /// </summary>
    public const string KeyPrefix = "chakracore:";
}
