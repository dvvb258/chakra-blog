using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Domain;

namespace Identity.Application.Common;

/// <summary>
/// 撤销用户全部活动刷新令牌的共享辅助方法（兼容关系型数据库原子更新与内存测试库）
/// </summary>
internal static class RefreshTokenRevocationHelper
{
    internal static async Task<int> RevokeAllActiveTokensAsync(
        IdentityDbContext dbContext,
        long userId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
        {
            var activeTokens = await dbContext.RefreshTokens
                .Where(t => t.UserId == userId && !t.IsRevoked)
                .ToListAsync(cancellationToken);

            foreach (var token in activeTokens)
            {
                token.Revoke();
            }

            // 若当前正处于外层 SaveChanges 领域事件派发中，由外层统一落盘，避免重入触发领域事件循环
            var hasPendingDomainEvents = dbContext.ChangeTracker
                .Entries<Entity>()
                .Any(entry => entry.Entity.GetDomainEvents().Count > 0);

            if (activeTokens.Count > 0 && !hasPendingDomainEvents)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return activeTokens.Count;
        }

        return await dbContext.RefreshTokens
            .Where(t => t.UserId == userId && !t.IsRevoked)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.IsRevoked, true)
                    .SetProperty(t => t.RevokedAt, utcNow)
                    .SetProperty(t => t.UpdatedAt, utcNow)
                    .SetProperty(t => t.Version, t => t.Version + 1),
                cancellationToken);
    }
}
