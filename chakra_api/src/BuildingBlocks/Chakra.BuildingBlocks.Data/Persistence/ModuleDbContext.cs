using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Data.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Chakra.BuildingBlocks.Data.Persistence;

/// <summary>
/// Base EF Core <see cref="DbContext"/> for isolated modular schemas.
/// Enforces global entity conventions, outbox table mapping without duplicate migrations,
/// and uniform translation of <see cref="DbUpdateConcurrencyException"/> into <see cref="ConcurrencyException"/>.
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    /// <summary>
    /// Dedicated PostgreSQL schema owned by this module (e.g., <c>platform</c>, <c>identity</c>).
    /// </summary>
    public abstract string Schema { get; }

    /// <summary>
    /// Indicates whether this context owns the <c>platform.outbox_messages</c> table migration.
    /// Only <c>PlatformDbContext</c> should return <c>true</c>; all other modules exclude it from migrations.
    /// </summary>
    protected virtual bool OwnsOutboxTable => false;

    /// <summary>
    /// Transactional outbox messages participating in the context's atomic <see cref="DbContext.SaveChangesAsync(CancellationToken)"/> transaction.
    /// </summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleDbContext"/> class.
    /// </summary>
    /// <param name="options">Configured DbContext options.</param>
    protected ModuleDbContext(DbContextOptions options)
        : base(options)
    {
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            if (OwnsOutboxTable)
            {
                builder.ToTable("outbox_messages", "platform");
            }
            else
            {
                builder.ToTable("outbox_messages", "platform", t => t.ExcludeFromMigrations());
            }

            builder.HasKey(x => x.Id);
            builder.Property(x => x.EventName).IsRequired().HasMaxLength(256);
            builder.Property(x => x.Payload).IsRequired().HasColumnType("jsonb");
            builder.Property(x => x.Status)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(32);
            builder.Property(x => x.LastError).HasMaxLength(2000);
            builder.HasIndex(x => new { x.Status, x.NextRetryAt, x.OccurredAt });
        });

        modelBuilder.ApplyEntityConventions(Schema);
    }

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(innerException: ex);
        }
    }

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(innerException: ex);
        }
    }
}
