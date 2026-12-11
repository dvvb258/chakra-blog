using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Platform.Application.Configs;

/// <summary>
/// Read-only query returning public platform configurations for client bootstrap.
/// </summary>
public sealed record GetPublicConfigsQuery : IQuery<Result<IReadOnlyDictionary<string, string>>>;

/// <summary>
/// Handles <see cref="GetPublicConfigsQuery"/> with cache-aside lookup.
/// </summary>
public sealed class GetPublicConfigsHandler(PlatformDbContext dbContext, ICacheService cacheService)
    : IQueryHandler<GetPublicConfigsQuery, Result<IReadOnlyDictionary<string, string>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<string, string>>> Handle(
        GetPublicConfigsQuery request,
        CancellationToken cancellationToken)
    {
        var map = await cacheService.GetOrSetAsync<IReadOnlyDictionary<string, string>>(
            "platform:configs:public",
            async ct => await dbContext.SystemConfigs
                .AsNoTracking()
                .Where(x => x.IsPublic)
                .OrderBy(x => x.Key)
                .ToDictionaryAsync(x => x.Key, x => x.Value, StringComparer.Ordinal, ct),
            TimeSpan.FromMinutes(10),
            cancellationToken);

        return Result.Success(map);
    }
}
