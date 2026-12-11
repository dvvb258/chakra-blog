using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Auth;

/// <summary>
/// Hierarchical navigation menu node returned to the frontend shell for the current user.
/// </summary>
/// <param name="Id">Menu identifier.</param>
/// <param name="Code">Unique menu code.</param>
/// <param name="Title">Display title.</param>
/// <param name="Type">Menu node category.</param>
/// <param name="Path">Optional route path.</param>
/// <param name="Component">Optional frontend view component.</param>
/// <param name="Icon">Optional icon identifier.</param>
/// <param name="PermissionCode">Optional permission code.</param>
/// <param name="SortOrder">Sort order.</param>
/// <param name="Children">Child menu nodes.</param>
public sealed record MenuTreeNodeDto(
    long Id,
    string Code,
    string Title,
    MenuType Type,
    string? Path,
    string? Component,
    string? Icon,
    string? PermissionCode,
    int SortOrder,
    IReadOnlyList<MenuTreeNodeDto> Children);

/// <summary>
/// Authenticated user profile, granted permissions, and dynamic navigation tree.
/// </summary>
/// <param name="User">User summary.</param>
/// <param name="IsSuperAdmin">Whether the user holds super-administrator privileges.</param>
/// <param name="Roles">Assigned role codes.</param>
/// <param name="Permissions">Effective granted permission codes for active modules.</param>
/// <param name="Menus">Authorized navigation menu tree for active modules.</param>
/// <param name="ActiveModules">Active module names mounted in the running host.</param>
public sealed record CurrentUserProfileDto(
    UserSummaryDto User,
    bool IsSuperAdmin,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<MenuTreeNodeDto> Menus,
    IReadOnlyList<string> ActiveModules);

/// <summary>
/// Query retrieving the authenticated user's profile, permissions, and dynamic navigation menu tree.
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
public sealed record GetCurrentUserProfileQuery(long UserId) : IQuery<Result<CurrentUserProfileDto>>;

/// <summary>
/// Handles <see cref="GetCurrentUserProfileQuery"/>.
/// </summary>
public sealed class GetCurrentUserProfileHandler(
    SystemDbContext dbContext,
    IPermissionChecker permissionChecker,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders,
    IModuleCatalog? moduleCatalog = null)
    : IQueryHandler<GetCurrentUserProfileQuery, Result<CurrentUserProfileDto>>
{
    /// <inheritdoc />
    public async Task<Result<CurrentUserProfileDto>> Handle(
        GetCurrentUserProfileQuery request,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

        if (user is null)
        {
            return Result<CurrentUserProfileDto>.NotFound("IDENTITY.USER_NOT_FOUND", "User account was not found.");
        }

        var roleRows = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == user.Id
            select new { r.Id, r.Code })
            .ToListAsync(cancellationToken);

        var roles = roleRows.Select(r => r.Code).Distinct(StringComparer.Ordinal).OrderBy(x => x).ToList();
        var activePermissionSet = permissionProviders
            .SelectMany(p => p.GetPermissions())
            .Select(p => p.Code)
            .ToHashSet(StringComparer.Ordinal);
        var grantedSet = await permissionChecker.GetUserPermissionsAsync(user.Id, cancellationToken);
        var isSuperAdmin = user.IsSuperAdmin;

        IReadOnlyList<string> permissions = isSuperAdmin
            ? activePermissionSet
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList()
            : grantedSet
                .Where(activePermissionSet.Contains)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();

        var allVisibleMenus = await dbContext.Menus
            .AsNoTracking()
            .Where(m => m.IsVisible && m.Type != MenuType.Button)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

        HashSet<long>? roleBoundMenuIds = null;
        if (!isSuperAdmin)
        {
            var roleIds = roleRows.Select(r => r.Id).ToArray();
            roleBoundMenuIds = await dbContext.RoleMenus
                .AsNoTracking()
                .Where(rm => roleIds.Contains(rm.RoleId))
                .Select(rm => rm.MenuId)
                .ToHashSetAsync(cancellationToken);
        }

        var filteredMenus = allVisibleMenus
            .Where(m =>
            {
                // Hide menus bound to a permission whose owning module is currently disabled/unmounted.
                if (!string.IsNullOrWhiteSpace(m.PermissionCode)
                    && !activePermissionSet.Contains(m.PermissionCode))
                {
                    return false;
                }

                if (isSuperAdmin)
                {
                    return true;
                }

                if (m.Type == MenuType.Directory)
                {
                    return true;
                }

                var hasMenuBinding = roleBoundMenuIds!.Contains(m.Id);
                var hasPerm = string.IsNullOrWhiteSpace(m.PermissionCode) || grantedSet.Contains(m.PermissionCode);
                return hasMenuBinding && hasPerm;
            })
            .ToList();

        var tree = BuildMenuTree(filteredMenus, parentId: null, new HashSet<long>(), 0);
        IReadOnlyList<string> activeModules = moduleCatalog?.Modules.Select(m => m.Name).ToArray() ?? [];

        return Result.Success(new CurrentUserProfileDto(
            new UserSummaryDto(user.Id, user.Username, user.Nickname, user.Email, user.Avatar, user.IsActive),
            isSuperAdmin,
            roles,
            permissions,
            tree,
            activeModules));
    }

    private static List<MenuTreeNodeDto> BuildMenuTree(
        List<Menu> menus,
        long? parentId,
        HashSet<long> activePath,
        int depth)
    {
        const int maxDepth = 32;
        if (depth >= maxDepth)
        {
            return [];
        }

        var result = new List<MenuTreeNodeDto>();

        foreach (var menu in menus.Where(m => m.ParentId == parentId).OrderBy(m => m.SortOrder).ThenBy(m => m.Id))
        {
            if (!activePath.Add(menu.Id))
            {
                continue;
            }

            var children = BuildMenuTree(menus, menu.Id, activePath, depth + 1);
            activePath.Remove(menu.Id);

            // Prune empty directory nodes that contain no accessible child pages.
            if (menu.Type == MenuType.Directory && children.Count == 0)
            {
                continue;
            }

            result.Add(new MenuTreeNodeDto(
                menu.Id,
                menu.Code,
                menu.Title,
                menu.Type,
                menu.Path,
                menu.Component,
                menu.Icon,
                menu.PermissionCode,
                menu.SortOrder,
                children));
        }

        return result;
    }
}
