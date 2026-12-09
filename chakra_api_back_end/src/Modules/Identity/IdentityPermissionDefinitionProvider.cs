using SharedKernel.Constants;
using SharedKernel.Modularity;

namespace Identity;

/// <summary>
/// Identity 模块权限定义提供器
/// </summary>
public sealed class IdentityPermissionDefinitionProvider : IPermissionDefinitionProvider
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionMetadata> GetPermissions() =>
    [
        new(IdentityPermissions.RoleView, "查看角色", "角色权限", "查看系统角色列表与已分配菜单权限"),
        new(IdentityPermissions.RoleCreate, "新建角色", "角色权限", "创建自定义系统角色"),
        new(IdentityPermissions.RoleEdit, "编辑角色", "角色权限", "配置角色名称、描述及树形权限勾选"),
        new(IdentityPermissions.RoleDelete, "删除角色", "角色权限", "删除自定义角色（受系统角色防死锁保护）"),
        new(IdentityPermissions.MenuView, "查看菜单", "菜单管理", "查看全量系统菜单与权限树列表"),
        new(IdentityPermissions.MenuEdit, "维护菜单", "菜单管理", "创建、编辑与删除系统菜单和按钮权限项"),
        new(IdentityPermissions.UserView, "查看用户", "用户管理", "查看系统用户列表与最后登录时间"),
        new(IdentityPermissions.UserRoleUpdate, "分配角色", "用户管理", "为用户调整分配系统角色"),
    ];
}
