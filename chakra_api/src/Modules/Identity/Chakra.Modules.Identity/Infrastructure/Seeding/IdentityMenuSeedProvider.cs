using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Identity.Domain.Constants;

namespace Chakra.Modules.Identity.Infrastructure.Seeding;

/// <summary>
/// Contributes default administrative menu and button seeds for the Identity module.
/// </summary>
public sealed class IdentityMenuSeedProvider : IMenuSeedProvider
{
    /// <inheritdoc />
    public IReadOnlyList<MenuSeedItem> GetMenuSeeds() =>
    [
        new("identity", null, "Identity & Access", MenuType.Directory, "/identity", Icon: "shield", SortOrder: 300),
        new("identity:users", "identity", "Users", MenuType.Page, "/identity/users", "identity/users/index", "users", IdentityPermissions.UserView, 301),
        new("identity:users:manage", "identity:users", "Manage Users", MenuType.Button, PermissionCode: IdentityPermissions.UserManage, SortOrder: 302),
        new("identity:roles", "identity", "Roles", MenuType.Page, "/identity/roles", "identity/roles/index", "key", IdentityPermissions.RoleView, 303),
        new("identity:roles:manage", "identity:roles", "Manage Roles", MenuType.Button, PermissionCode: IdentityPermissions.RoleManage, SortOrder: 304),
        new("identity:menus", "identity", "Menus", MenuType.Page, "/identity/menus", "identity/menus/index", "menu", IdentityPermissions.MenuView, 305),
        new("identity:menus:manage", "identity:menus", "Manage Menus", MenuType.Button, PermissionCode: IdentityPermissions.MenuManage, SortOrder: 306),
    ];
}
