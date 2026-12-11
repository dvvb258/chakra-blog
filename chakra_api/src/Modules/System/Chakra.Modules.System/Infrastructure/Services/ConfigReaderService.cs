using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Infrastructure.Services;

/// <summary>
/// Cache-aside implementation of <see cref="IConfigReader"/> for cross-module read-only parameter lookup.
/// </summary>
public sealed class ConfigReaderService(SystemDbContext dbContext, ICacheService cacheService) : IConfigReader
{
    /// <inheritdoc />
    public async Task<string?> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var normalizedKey = key.Trim();

        return await cacheService.GetOrSetAsync<string?>(
            SystemCacheKeys.Config(normalizedKey),
            async ct => await dbContext.SystemConfigs
                .AsNoTracking()
                .Where(x => x.Key == normalizedKey)
                .Select(x => x.Value)
                .FirstOrDefaultAsync(ct),
            TimeSpan.FromMinutes(10),
            cancellationToken);
    }
}
