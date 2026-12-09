using Chakra.BuildingBlocks.Core.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Chakra.BuildingBlocks.Data.Interceptors;

/// <summary>
/// Step 1 of the <c>SaveChangesAsync</c> pipeline: dispatches in-process <see cref="IDomainEvent"/> instances
/// in a bounded <c>while</c> loop before audit enrichment and transaction commit.
/// Domain event handlers must modify tracked entities without calling <c>SaveChangesAsync</c>.
/// </summary>
public sealed class DomainEventInterceptor : SaveChangesInterceptor
{
    private const int MaxDispatchDepth = 10;
    private readonly IPublisher _publisher;

    /// <summary>
    /// Initializes a new instance of the <see cref="DomainEventInterceptor"/> class.
    /// </summary>
    /// <param name="publisher">MediatR publisher.</param>
    public DomainEventInterceptor(IPublisher publisher)
    {
        _publisher = publisher;
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            DispatchDomainEventsAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        }

        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            await DispatchDomainEventsAsync(eventData.Context, cancellationToken);
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private async Task DispatchDomainEventsAsync(DbContext context, CancellationToken cancellationToken)
    {
        var depth = 0;

        while (true)
        {
            var entitiesWithEvents = context.ChangeTracker
                .Entries<Entity>()
                .Select(e => e.Entity)
                .Where(e => e.DomainEvents.Count > 0)
                .ToList();

            if (entitiesWithEvents.Count == 0)
            {
                break;
            }

            depth++;
            if (depth > MaxDispatchDepth)
            {
                throw new InvalidOperationException(
                    $"Domain event dispatch exceeded maximum depth of {MaxDispatchDepth}. Check for cyclic domain event handlers.");
            }

            var events = entitiesWithEvents
                .SelectMany(e => e.DomainEvents)
                .ToList();

            // Clear events prior to publishing so cascading handlers do not re-dispatch already collected events.
            foreach (var entity in entitiesWithEvents)
            {
                entity.ClearDomainEvents();
            }

            foreach (var domainEvent in events)
            {
                await _publisher.Publish(domainEvent, cancellationToken);
            }
        }
    }
}
