using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Platform.Contracts;
using Chakra.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Platform.Infrastructure.Services;

/// <summary>
/// Cache-aside implementation of <see cref="IConfigReader"/> for cross-module read-only parameter lookup.
/// </summary>
public sealed class ConfigReaderService(PlatformDbContext dbContext, ICacheService cacheService) : IConfigReader
{
    /// <inheritdoc />
    public async Task<string?> GetValueAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var normalizedKey = key.Trim();

        return await cacheService.GetOrSetAsync<string?>(
            $"platform:config:{normalizedKey}",
            async ct => await dbContext.SystemConfigs
                .AsNoTracking()
                .Where(x => x.Key == normalizedKey)
                .Select(x => x.Value)
                .FirstOrDefaultAsync(ct),
            TimeSpan.FromMinutes(10),
            cancellationToken);
    }
}
