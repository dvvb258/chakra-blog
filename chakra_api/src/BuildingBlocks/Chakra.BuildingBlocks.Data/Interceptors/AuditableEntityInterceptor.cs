using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Chakra.BuildingBlocks.Data.Interceptors;

/// <summary>
/// Step 2 of the <c>SaveChangesAsync</c> pipeline (executed after <see cref="DomainEventInterceptor"/>):
/// assigns fallback Snowflake IDs (<c>Added &amp;&amp; Id == 0</c>), UTC timestamps via <see cref="TimeProvider"/>,
/// actor user IDs, soft-deletion metadata, and optimistic concurrency versions.
/// </summary>
public sealed class AuditableEntityInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditableEntityInterceptor"/> class.
    /// </summary>
    /// <param name="currentUser">Current user accessor.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public AuditableEntityInterceptor(ICurrentUser currentUser, TimeProvider timeProvider)
    {
        _currentUser = currentUser;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ApplyAuditMetadata(eventData.Context);
        }

        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ApplyAuditMetadata(eventData.Context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyAuditMetadata(DbContext context)
    {
        var utcNow = _timeProvider.GetUtcNow();
        long? actorId = _currentUser.IsAuthenticated && _currentUser.UserId > 0
            ? _currentUser.UserId
            : null;

        foreach (var entry in context.ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Added && entry.Entity.Id == 0)
            {
                entry.Entity.Id = SnowflakeIdGenerator.NextId();
            }

            if (entry.Entity is not AuditableEntity auditable)
            {
                continue;
            }

            if (entry.State == EntityState.Added)
            {
                auditable.CreatedAt = utcNow;
                auditable.CreatedBy = actorId;
                auditable.UpdatedAt = utcNow;
                auditable.UpdatedBy = actorId;
                if (auditable.IsDeleted)
                {
                    auditable.DeletedAt ??= utcNow;
                    auditable.DeletedBy ??= actorId;
                }

                if (auditable.Version <= 0)
                {
                    auditable.Version = 1;
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                var isDeletedProp = entry.Property(nameof(AuditableEntity.IsDeleted));
                if (isDeletedProp.IsModified)
                {
                    if (auditable.IsDeleted)
                    {
                        auditable.DeletedAt = utcNow;
                        auditable.DeletedBy = actorId;
                    }
                    else
                    {
                        auditable.DeletedAt = null;
                        auditable.DeletedBy = null;
                    }
                }

                auditable.UpdatedAt = utcNow;
                auditable.UpdatedBy = actorId;
                auditable.Version++;
            }
        }
    }
}
