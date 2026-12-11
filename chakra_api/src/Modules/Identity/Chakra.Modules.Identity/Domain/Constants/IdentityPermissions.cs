namespace Chakra.Modules.Identity.Domain.Constants;

/// <summary>
/// Permission codes declared by the Identity module.
/// </summary>
public static class IdentityPermissions
{
    /// <summary>Allows viewing user accounts.</summary>
    public const string UserView = "identity:user:view";

    /// <summary>Allows creating, updating, disabling, and deleting user accounts.</summary>
    public const string UserManage = "identity:user:manage";

    /// <summary>Allows viewing roles and assigned permissions/menus.</summary>
    public const string RoleView = "identity:role:view";

    /// <summary>Allows creating, updating, deleting, and assigning permissions/menus to roles.</summary>
    public const string RoleManage = "identity:role:manage";

    /// <summary>Allows viewing administrative navigation menus.</summary>
    public const string MenuView = "identity:menu:view";

    /// <summary>Allows creating, updating, and deleting navigation menus.</summary>
    public const string MenuManage = "identity:menu:manage";

    /// <summary>Allows listing registered system permission definitions.</summary>
    public const string PermissionView = "identity:permission:view";
}
