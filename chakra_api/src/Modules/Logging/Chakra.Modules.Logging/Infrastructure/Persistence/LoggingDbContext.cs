using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.Modules.Logging.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Logging.Infrastructure.Persistence;

/// <summary>
/// Logging module <see cref="ModuleDbContext"/> owning the <c>logging</c> schema.
/// </summary>
public sealed class LoggingDbContext : ModuleDbContext
{
    /// <inheritdoc />
    public override string Schema => "logging";

    /// <summary>
    /// Audit and unhandled-exception log entries.
    /// </summary>
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    /// <summary>
    /// Initializes a new instance of the <see cref="LoggingDbContext"/> class.
    /// </summary>
    /// <param name="options">Configured DbContext options.</param>
    public LoggingDbContext(DbContextOptions<LoggingDbContext> options)
        : base(options)
    {
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LoggingDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
