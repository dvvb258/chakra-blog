namespace Chakra.ApiHost.Configuration;

/// <summary>
/// Controls runtime filtering of optional business modules mounted by <c>Chakra.ApiHost</c>.
/// Mandatory system kernel modules (<see cref="Chakra.BuildingBlocks.Core.Abstractions.IChakraModule.IsCore"/>)
/// are always enabled regardless of this configuration.
/// </summary>
public sealed class ModulesOptions
{
    /// <summary>
    /// Configuration section name (<c>Modules</c>).
    /// </summary>
    public const string SectionName = "Modules";

    /// <summary>
    /// When <c>true</c>, only business modules explicitly listed in <see cref="Enabled"/> are loaded.
    /// Useful when running in core-only mode (<c>Enabled = []</c>).
    /// </summary>
    public bool RestrictBusinessModules { get; set; }

    /// <summary>
    /// Optional allowlist of business module names to mount at runtime (case-insensitive).
    /// When non-empty (and not containing <c>*</c> or <c>All</c>), only the listed business modules are enabled.
    /// </summary>
    public string[] Enabled { get; set; } = [];
}
