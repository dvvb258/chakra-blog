namespace Platform.Application.Common;

/// <summary>
/// Configuration options for local disk static file storage.
/// </summary>
public sealed class LocalStorageSettings
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Storage:Local";

    /// <summary>
    /// Physical upload directory path (relative to content root or absolute). Default: <c>uploads</c>.
    /// </summary>
    public string UploadDir { get; set; } = "uploads";

    /// <summary>
    /// Public HTTP request prefix for uploaded files. Default: <c>/uploads</c>.
    /// </summary>
    public string RequestPath { get; set; } = "/uploads";

    /// <summary>
    /// Optional public base URL. When omitted, root-relative paths are returned.
    /// </summary>
    public string? PublicUrl { get; set; }
}
