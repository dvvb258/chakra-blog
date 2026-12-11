using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.Modules.Platform.Domain.Constants;

namespace Chakra.Modules.Platform.Infrastructure.Seeding;

/// <summary>
/// Declares RBAC permission metadata owned by the Platform module.
/// </summary>
public sealed class PlatformPermissionProvider : IPermissionDefinitionProvider
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionMetadata> GetPermissions() =>
    [
        new(PlatformPermissions.ConfigView, "View System Configs", "Platform", "Read system configuration parameters."),
        new(PlatformPermissions.ConfigManage, "Manage System Configs", "Platform", "Create, update, and delete system configuration parameters."),
    ];
}
