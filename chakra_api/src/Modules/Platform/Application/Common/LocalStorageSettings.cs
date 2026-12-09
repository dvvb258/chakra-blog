using System.ComponentModel.DataAnnotations;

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
    [Required(AllowEmptyStrings = false)]
    public string UploadDir { get; set; } = "uploads";

    /// <summary>
    /// Public HTTP request prefix for uploaded files. Default: <c>/uploads</c>.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string RequestPath { get; set; } = "/uploads";

    /// <summary>
    /// Optional public base URL. When omitted, root-relative paths are returned.
    /// </summary>
    [Url]
    public string? PublicUrl { get; set; }

    /// <summary>
    /// Resolves the physical upload root path against the host content root.
    /// </summary>
    /// <param name="contentRootPath">Application content root path.</param>
    /// <returns>Normalized absolute directory path.</returns>
    public string ResolvePhysicalRoot(string contentRootPath)
    {
        var dir = UploadDir.Trim();
        return Path.IsPathRooted(dir) ? dir : Path.Combine(contentRootPath, dir);
    }

    /// <summary>
    /// Returns <see cref="RequestPath"/> normalized with a leading slash and no trailing slash.
    /// </summary>
    /// <returns>Normalized request path prefix.</returns>
    public string GetNormalizedRequestPath()
    {
        var path = RequestPath.Trim().TrimEnd('/');
        return path.StartsWith('/') ? path : "/" + path;
    }
}
