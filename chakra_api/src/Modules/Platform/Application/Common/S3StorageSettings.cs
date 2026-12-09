namespace Platform.Application.Common;

/// <summary>
/// 通用 S3 兼容对象存储配置（支持七牛云 S3、MinIO、阿里云 OSS、AWS S3 等）
/// </summary>
public sealed class S3StorageSettings
{
    /// <summary>
    /// 配置节点名称
    /// </summary>
    public const string SectionName = "S3Storage";

    /// <summary>
    /// S3 服务端点
    /// </summary>
    public string ServiceUrl { get; set; } = string.Empty;

    /// <summary>
    /// S3 服务端点别名（兼容 Endpoint 命名）
    /// </summary>
    public string Endpoint
    {
        get => ServiceUrl;
        set => ServiceUrl = value;
    }

    /// <summary>
    /// S3 访问密钥 ID
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// S3 私有密钥
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// 存储桶名称
    /// </summary>
    public string BucketName { get; set; } = string.Empty;

    /// <summary>
    /// 存储桶名称别名（兼容 Bucket 命名）
    /// </summary>
    public string Bucket
    {
        get => BucketName;
        set => BucketName = value;
    }

    /// <summary>
    /// 存储区域（Region），默认 auto
    /// </summary>
    public string Region { get; set; } = "auto";

    /// <summary>
    /// 公开访问基础域名
    /// </summary>
    public string PublicUrl { get; set; } = string.Empty;

    /// <summary>
    /// 是否强制使用路径样式（ForcePathStyle），默认 true
    /// </summary>
    public bool ForcePathStyle { get; set; } = true;
}
