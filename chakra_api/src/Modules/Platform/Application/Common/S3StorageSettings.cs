namespace Platform.Application.Common;

/// <summary>
/// Configuration options for S3-compatible object storage providers (AWS S3, MinIO, Cloudflare R2, etc.).
/// </summary>
public sealed class S3StorageSettings
{
    /// <summary>
    /// Legacy configuration section name kept for backward compatibility.
    /// </summary>
    public const string SectionName = "S3Storage";

    /// <summary>
    /// S3 service endpoint URL.
    /// </summary>
    public string ServiceUrl { get; set; } = string.Empty;

    /// <summary>
    /// Alias for <see cref="ServiceUrl"/>.
    /// </summary>
    public string Endpoint
    {
        get => ServiceUrl;
        set => ServiceUrl = value;
    }

    /// <summary>
    /// S3 access key ID.
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// S3 secret access key.
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// Target bucket name.
    /// </summary>
    public string BucketName { get; set; } = string.Empty;

    /// <summary>
    /// Alias for <see cref="BucketName"/>.
    /// </summary>
    public string Bucket
    {
        get => BucketName;
        set => BucketName = value;
    }

    /// <summary>
    /// Storage region (default: <c>auto</c>).
    /// </summary>
    public string Region { get; set; } = "auto";

    /// <summary>
    /// Optional public CDN or bucket base URL.
    /// </summary>
    public string PublicUrl { get; set; } = string.Empty;

    /// <summary>
    /// Whether to force path-style S3 addressing (default: <c>true</c>).
    /// </summary>
    public bool ForcePathStyle { get; set; } = true;
}
