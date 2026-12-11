using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Cached <see cref="IPermissionChecker"/> resolving effective permission codes (or super-admin wildcard)
/// for authenticated users from <c>identity</c> RBAC tables.
/// </summary>
public sealed class PermissionChecker(IdentityDbContext dbContext, ICacheService cacheService) : IPermissionChecker
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> GetUserPermissionsAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var codes = await cacheService.GetOrSetAsync(
            IdentityCacheKeys.UserPermissions(userId),
            async ct =>
            {
                var user = await dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.IsActive, u.IsSuperAdmin })
                    .FirstOrDefaultAsync(ct);

                if (user is null || !user.IsActive)
                {
                    return Array.Empty<string>();
                }

                if (user.IsSuperAdmin)
                {
                    return [PermissionMetadata.SuperAdminWildcard];
                }

                var permissions = await (
                    from ur in dbContext.UserRoles.AsNoTracking()
                    join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                    join rp in dbContext.RolePermissions.AsNoTracking() on r.Id equals rp.RoleId
                    where ur.UserId == userId
                    select rp.PermissionCode)
                    .Distinct()
                    .ToArrayAsync(ct);

                return permissions;
            },
            CacheDuration,
            cancellationToken);

        return new HashSet<string>(codes, StringComparer.Ordinal);
    }
}
