using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Cached <see cref="IUserAccessValidator"/> ensuring disabled, deleted, or token-revoked users
/// are rejected immediately on subsequent JWT bearer requests.
/// </summary>
public sealed class UserAccessValidator(IdentityDbContext dbContext, ICacheService cacheService) : IUserAccessValidator
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public async Task<bool> ValidateAsync(
        long userId,
        DateTimeOffset tokenIssuedAt,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return false;
        }

        var snapshot = await cacheService.GetOrSetAsync<CachedUserAccess?>(
            IdentityCacheKeys.UserAccess(userId),
            async ct => await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new CachedUserAccess(u.IsActive, u.TokenValidAfter))
                .FirstOrDefaultAsync(ct),
            CacheDuration,
            cancellationToken);

        if (snapshot is null || !snapshot.IsActive)
        {
            return false;
        }

        return tokenIssuedAt >= snapshot.TokenValidAfter;
    }

    private sealed record CachedUserAccess(bool IsActive, DateTimeOffset TokenValidAfter);
}
