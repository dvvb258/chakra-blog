using System.ComponentModel.DataAnnotations;

namespace Chakra.BuildingBlocks.Infrastructure.Storage;

/// <summary>
/// Configuration options for file storage providers.
/// </summary>
public sealed class StorageOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Storage";

    /// <summary>
    /// Root folder for local disk storage (relative to host content root or absolute path).
    /// </summary>
    [Required]
    public string LocalBasePath { get; set; } = "uploads";

    /// <summary>
    /// Maximum allowed file size in bytes (default 10 MB).
    /// </summary>
    [Range(1024, 104857600)]
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
}
