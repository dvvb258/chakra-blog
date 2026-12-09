namespace ApiHost.DTOs;

/// <summary>
/// 系统核心功能开关状态
/// </summary>
public sealed record SystemFeaturesDto
{
    /// <summary>
    /// 是否开启 GitHub 快捷登录与账号绑定
    /// </summary>
    public bool GithubLogin { get; init; }

    /// <summary>
    /// 媒体文件存储模式：Local（本地磁盘静态目录）或 S3
    /// </summary>
    public string StorageProvider { get; init; } = "Local";

    /// <summary>
    /// 是否开启 Redis 分布式缓存与并发控制
    /// </summary>
    public bool RedisEnabled { get; init; }
}
