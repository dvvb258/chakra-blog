using System.Diagnostics.CodeAnalysis;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Data.Interceptors;
using Chakra.BuildingBlocks.Data.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace Chakra.BuildingBlocks.Data.Persistence;

/// <summary>
/// Base EF Core <see cref="DbContext"/> for isolated modular schemas.
/// Enforces global entity conventions, outbox table mapping without duplicate migrations,
/// and uniform translation of database concurrency/uniqueness exceptions into application exceptions.
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    /// <summary>
    /// PostgreSQL schema hosting the shared <c>outbox_messages</c> table.
    /// </summary>
    public const string OutboxSchema = "system";

    /// <summary>
    /// Dedicated PostgreSQL schema owned by this module (e.g., <c>system</c>, <c>logging</c>).
    /// </summary>
    public abstract string Schema { get; }

    /// <summary>
    /// Indicates whether this context owns the <c>system.outbox_messages</c> table migration.
    /// Only <c>SystemDbContext</c> should return <c>true</c>; all other modules exclude it from migrations.
    /// </summary>
    protected virtual bool OwnsOutboxTable => false;

    /// <summary>
    /// Public indicator showing whether this context owns the shared outbox table migration.
    /// </summary>
    public bool IsOutboxTableOwner => OwnsOutboxTable;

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
                builder.ToTable("outbox_messages", OutboxSchema);
            }
            else
            {
                builder.ToTable("outbox_messages", OutboxSchema, t => t.ExcludeFromMigrations());
            }

            builder.HasKey(x => x.Id);
            builder.Property(x => x.EventName).IsRequired().HasMaxLength(256);
            builder.Property(x => x.Payload).IsRequired().HasColumnType("jsonb");
            builder.Property(x => x.Status)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(32);
            builder.Property(x => x.LastError).HasMaxLength(2000);
            builder.HasIndex(x => new { x.Status, x.NextRetryAt, x.OccurredAt })
                .HasFilter("status IN ('Pending', 'Processing')");
            builder.HasIndex(x => x.ProcessedAt)
                .HasFilter("status = 'Processed'");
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
        catch (Exception ex)
        {
            RollbackStagedOutboxMessages();
            ThrowMappedPersistenceException(ex);
            throw;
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
        catch (Exception ex)
        {
            RollbackStagedOutboxMessages();
            ThrowMappedPersistenceException(ex);
            throw;
        }
    }

    private void RollbackStagedOutboxMessages()
    {
        // Ensures staged outbox messages are restored even when a provider (e.g., EF InMemory) throws before SaveChangesFailed.
        var interceptors = this.GetService<IDbContextOptions>()
            .FindExtension<CoreOptionsExtension>()?
            .Interceptors?
            .OfType<OutboxSaveChangesInterceptor>();

        if (interceptors is null)
        {
            return;
        }

        foreach (var interceptor in interceptors)
        {
            interceptor.RollbackStagedMessages(this);
        }
    }

    private static void ThrowMappedPersistenceException(Exception ex)
    {
        if (ex is DbUpdateConcurrencyException concurrencyEx)
        {
            throw new ConcurrencyException(innerException: concurrencyEx);
        }

        if (ex is DbUpdateException updateEx && TryTranslatePostgresException(updateEx, out var translated))
        {
            throw translated;
        }
    }

    private static bool TryTranslatePostgresException(
        DbUpdateException ex,
        [NotNullWhen(true)] out Exception? translated)
    {
        if (ex.InnerException is PostgresException pgEx)
        {
            switch (pgEx.SqlState)
            {
                case PostgresErrorCodes.UniqueViolation:
                    translated = new ConflictException(
                        "The resource already exists or violates a unique constraint.",
                        "SYSTEM.CONFLICT",
                        ex);
                    return true;

                case PostgresErrorCodes.ForeignKeyViolation:
                    translated = new ConflictException(
                        "The operation conflicts with an existing reference in another record.",
                        "SYSTEM.REFERENCE_CONFLICT",
                        ex);
                    return true;

                case PostgresErrorCodes.SerializationFailure:
                case PostgresErrorCodes.DeadlockDetected:
                    translated = new ConcurrencyException(
                        "A database concurrency conflict occurred. Please retry.",
                        ex);
                    return true;
            }
        }

        translated = null;
        return false;
    }
}
