using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Cache eviction service invalidating cached user access status and permission sets.
/// </summary>
public sealed class IdentityCacheInvalidator(IdentityDbContext dbContext, ICacheService cacheService)
    : IIdentityCacheInvalidator
{
    /// <inheritdoc />
    public Task InvalidateUserAccessAsync(long userId, CancellationToken cancellationToken = default)
        => cacheService.RemoveAsync(IdentityCacheKeys.UserAccess(userId), cancellationToken);

    /// <inheritdoc />
    public Task InvalidateUserPermissionsAsync(long userId, CancellationToken cancellationToken = default)
        => cacheService.RemoveAsync(IdentityCacheKeys.UserPermissions(userId), cancellationToken);

    /// <inheritdoc />
    public async Task InvalidateUsersByRoleAsync(long roleId, CancellationToken cancellationToken = default)
    {
        var userIds = await dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.RoleId == roleId)
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var batch in userIds.Chunk(50))
        {
            await Task.WhenAll(batch.Select(userId =>
                cacheService.RemoveAsync(IdentityCacheKeys.UserPermissions(userId), cancellationToken)));
        }
    }
}
