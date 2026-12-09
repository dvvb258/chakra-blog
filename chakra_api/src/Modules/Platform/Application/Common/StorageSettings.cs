using System.ComponentModel.DataAnnotations;

namespace Platform.Application.Common;

/// <summary>
/// Root storage provider selection options.
/// </summary>
public sealed class StorageSettings
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Storage";

    /// <summary>
    /// Storage provider name: <c>Local</c> (default) or <c>S3</c>.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Provider { get; set; } = "Local";
}
