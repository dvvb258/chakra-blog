using Identity.Domain.Enums;
using SharedKernel.Application.Exceptions;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 菜单权限标识解析辅助器（防止按钮类菜单未传路径时发生空引用异常）
/// </summary>
internal static class MenuPermissionHelper
{
    public static string Resolve(MenuType menuType, string? path, string? permissionCode)
    {
        if (!string.IsNullOrWhiteSpace(permissionCode))
        {
            return permissionCode.Trim();
        }

        if (menuType == MenuType.Button || string.IsNullOrWhiteSpace(path))
        {
            throw new BusinessException("按钮权限项或无路由菜单必须提供权限标识代码", 400);
        }

        return path.Trim().TrimStart('/').Replace('/', ':');
    }
}
