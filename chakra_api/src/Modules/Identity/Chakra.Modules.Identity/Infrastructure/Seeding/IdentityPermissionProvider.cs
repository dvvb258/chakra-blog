using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.Modules.Identity.Domain.Constants;

namespace Chakra.Modules.Identity.Infrastructure.Seeding;

/// <summary>
/// Declares RBAC permission metadata owned by the Identity module.
/// </summary>
public sealed class IdentityPermissionProvider : IPermissionDefinitionProvider
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionMetadata> GetPermissions() =>
    [
        new(IdentityPermissions.UserView, "View Users", "Identity", "List and inspect user accounts."),
        new(IdentityPermissions.UserManage, "Manage Users", "Identity", "Create, update, disable, assign roles, and delete users."),
        new(IdentityPermissions.RoleView, "View Roles", "Identity", "List roles and inspect role permissions/menus."),
        new(IdentityPermissions.RoleManage, "Manage Roles", "Identity", "Create, update, delete roles and assign permissions or menus."),
        new(IdentityPermissions.MenuView, "View Menus", "Identity", "List navigation menus and action buttons."),
        new(IdentityPermissions.MenuManage, "Manage Menus", "Identity", "Create, update, and delete navigation menus."),
        new(IdentityPermissions.PermissionView, "View Permissions", "Identity", "List registered permission definitions."),
    ];
}
