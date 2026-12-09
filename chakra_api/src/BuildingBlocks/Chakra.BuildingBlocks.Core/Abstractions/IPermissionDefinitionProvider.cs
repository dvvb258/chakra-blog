using Chakra.BuildingBlocks.Core.Constants;

namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Contract for modules to declare permission metadata used by RBAC management and seeding.
/// </summary>
public interface IPermissionDefinitionProvider
{
    /// <summary>
    /// Returns all permissions declared by the current module.
    /// </summary>
    /// <returns>Read-only list of permission metadata.</returns>
    IReadOnlyList<PermissionMetadata> GetPermissions();
}
