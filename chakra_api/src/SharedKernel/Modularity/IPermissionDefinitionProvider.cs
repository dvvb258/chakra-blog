using SharedKernel.Constants;

namespace SharedKernel.Modularity;

/// <summary>
/// Contract for modules to declare permission metadata used by RBAC management.
/// </summary>
public interface IPermissionDefinitionProvider
{
    /// <summary>
    /// Returns all permissions declared by the current module.
    /// </summary>
    /// <returns>Read-only list of permission metadata.</returns>
    IReadOnlyList<PermissionMetadata> GetPermissions();
}
