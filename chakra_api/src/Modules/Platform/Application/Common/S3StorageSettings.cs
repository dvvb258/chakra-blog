using System.ComponentModel.DataAnnotations;

namespace Platform.Application.Common;

/// <summary>
/// Configuration options for S3-compatible object storage providers (AWS S3, MinIO, Cloudflare R2, etc.).
/// </summary>
public sealed class S3StorageSettings
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Storage:S3";

    /// <summary>
    /// S3 service endpoint URL.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    [Url]
    public string ServiceUrl { get; set; } = string.Empty;

    /// <summary>
    /// S3 access key ID.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// S3 secret access key.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// Target bucket name.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string BucketName { get; set; } = string.Empty;

    /// <summary>
    /// Storage region (default: <c>auto</c>).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Region { get; set; } = "auto";

    /// <summary>
    /// Optional public CDN or bucket base URL.
    /// </summary>
    [Url]
    public string? PublicUrl { get; set; }

    /// <summary>
    /// Whether to force path-style S3 addressing (default: <c>true</c>).
    /// </summary>
    public bool ForcePathStyle { get; set; } = true;
}
