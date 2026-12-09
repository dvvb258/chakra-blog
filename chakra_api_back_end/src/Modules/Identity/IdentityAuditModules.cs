namespace Identity;

/// <summary>
/// Identity 模块审计业务模块名常量
/// </summary>
public static class IdentityAuditModules
{
    /// <summary>权限管理模块（角色与菜单）</summary>
    public const string Role = "权限管理";

    /// <summary>用户管理模块</summary>
    public const string User = "用户管理";

    /// <summary>个人中心模块</summary>
    public const string Profile = "个人中心";

    /// <summary>身份认证模块（登录/Token续期等）</summary>
    public const string Auth = "身份认证";
}
