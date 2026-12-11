using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Platform.Domain.Entities;
using Chakra.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Platform.Infrastructure.Seeding;

/// <summary>
/// Idempotently seeds baseline platform configuration defaults on startup.
/// </summary>
public sealed class PlatformDataSeeder : IDataSeeder
{
    private readonly PlatformDbContext _dbContext;

    /// <inheritdoc />
    public int Order => 10;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformDataSeeder"/> class.
    /// </summary>
    /// <param name="dbContext">Platform DbContext.</param>
    public PlatformDataSeeder(PlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var defaults = new[]
        {
            SystemConfig.Create("site.name", "ChakraCore", "general", "Default system display name.", isPublic: true),
            SystemConfig.Create("site.initialized", "true", "general", "Indicates platform baseline initialization.", isPublic: true),
        };

        var keys = defaults.Select(d => d.Key).ToArray();
        var existingKeys = await _dbContext.SystemConfigs
            .Where(x => keys.Contains(x.Key))
            .Select(x => x.Key)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        var toInsert = defaults.Where(d => !existingKeys.Contains(d.Key)).ToList();
        if (toInsert.Count == 0)
        {
            return;
        }

        // Initial seed data should not emit business integration events on first-time provisioning.
        foreach (var item in toInsert)
        {
            item.ClearIntegrationEvents();
        }

        _dbContext.SystemConfigs.AddRange(toInsert);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
