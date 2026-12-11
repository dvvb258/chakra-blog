namespace Chakra.BuildingBlocks.Core.Constants;

/// <summary>
/// Metadata descriptor for a declared system or module permission.
/// </summary>
/// <param name="Code">Unique permission code (e.g., <c>identity:user:view</c>).</param>
/// <param name="Name">Human-readable display name.</param>
/// <param name="Module">Owning module or group name.</param>
/// <param name="Description">Optional detailed description.</param>
public sealed record PermissionMetadata(
    string Code,
    string Name,
    string Module,
    string? Description = null)
{
    /// <summary>
    /// Wildcard permission code returned by <see cref="Abstractions.IPermissionChecker"/> for active super administrators.
    /// </summary>
    public const string SuperAdminWildcard = "*";
}
