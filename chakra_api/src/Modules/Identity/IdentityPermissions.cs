namespace Identity;

/// <summary>
/// Identity 模块权限代号常量
/// </summary>
public static class IdentityPermissions
{
    /// <summary>查看系统角色列表</summary>
    public const string RoleView = "system:role:view";

    /// <summary>创建系统角色</summary>
    public const string RoleCreate = "system:role:create";

    /// <summary>编辑角色信息与权限</summary>
    public const string RoleEdit = "system:role:edit";

    /// <summary>删除系统角色</summary>
    public const string RoleDelete = "system:role:delete";

    /// <summary>查看系统菜单树</summary>
    public const string MenuView = "system:menu:view";

    /// <summary>维护菜单与权限项（创建/编辑/删除）</summary>
    public const string MenuEdit = "system:menu:edit";

    /// <summary>查看用户列表</summary>
    public const string UserView = "system:user:view";

    /// <summary>分配用户角色</summary>
    public const string UserRoleUpdate = "system:user:role:update";
}
