using Chakra.Modules.Identity.Contracts;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Read-only implementation of <see cref="IUserLookupService"/> exposed via <c>Chakra.Modules.Identity.Contracts</c>.
/// </summary>
public sealed class UserLookupService(IdentityDbContext dbContext) : IUserLookupService
{
    /// <inheritdoc />
    public async Task<UserSummaryDto?> GetByIdAsync(long userId, CancellationToken cancellationToken = default)
    {
        return await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserSummaryDto(u.Id, u.Username, u.Nickname, u.Email, u.Avatar, u.IsActive))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<long, UserSummaryDto>> GetByIdsAsync(
        IEnumerable<long> userIds,
        CancellationToken cancellationToken = default)
    {
        var distinctIds = userIds.Distinct().ToArray();
        if (distinctIds.Length == 0)
        {
            return new Dictionary<long, UserSummaryDto>();
        }

        return await dbContext.Users
            .AsNoTracking()
            .Where(u => distinctIds.Contains(u.Id))
            .Select(u => new UserSummaryDto(u.Id, u.Username, u.Nickname, u.Email, u.Avatar, u.IsActive))
            .ToDictionaryAsync(u => u.Id, cancellationToken);
    }
}
