using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.Modules.Platform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Platform module <see cref="ModuleDbContext"/> owning the <c>platform</c> schema
/// and the shared <c>platform.outbox_messages</c> migration.
/// </summary>
public sealed class PlatformDbContext : ModuleDbContext
{
    /// <inheritdoc />
    public override string Schema => "platform";

    /// <inheritdoc />
    protected override bool OwnsOutboxTable => true;

    /// <summary>
    /// Platform configuration entries.
    /// </summary>
    public DbSet<SystemConfig> SystemConfigs => Set<SystemConfig>();

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformDbContext"/> class.
    /// </summary>
    /// <param name="options">Configured DbContext options.</param>
    public PlatformDbContext(DbContextOptions<PlatformDbContext> options)
        : base(options)
    {
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
