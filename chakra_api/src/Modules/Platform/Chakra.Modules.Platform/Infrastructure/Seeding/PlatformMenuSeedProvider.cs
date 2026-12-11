using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Platform.Domain.Constants;

namespace Chakra.Modules.Platform.Infrastructure.Seeding;

/// <summary>
/// Contributes default administrative menu and button seeds for the Platform module.
/// </summary>
public sealed class PlatformMenuSeedProvider : IMenuSeedProvider
{
    /// <inheritdoc />
    public IReadOnlyList<MenuSeedItem> GetMenuSeeds() =>
    [
        new("platform", null, "Platform", MenuType.Directory, "/platform", Icon: "settings", SortOrder: 100),
        new("platform:configs", "platform", "System Configs", MenuType.Page, "/platform/configs", "platform/configs/index", "sliders", PlatformPermissions.ConfigView, 101),
        new("platform:configs:manage", "platform:configs", "Manage Configs", MenuType.Button, PermissionCode: PlatformPermissions.ConfigManage, SortOrder: 102),
    ];
}
