using Chakra.BuildingBlocks.Core.Events;

namespace Chakra.BuildingBlocks.Core.Domain;

/// <summary>
/// Lightweight base class for entities with Snowflake ID and domain/integration event buffers.
/// Keep <see cref="Id"/> at <c>0</c> during parameterless construction for ORM materialization;
/// assign IDs in factory methods or let the audit interceptor populate them on insert.
/// </summary>
public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];
    private readonly List<IIntegrationEvent> _integrationEvents = [];

    /// <summary>
    /// Entity Snowflake identifier.
    /// </summary>
    public long Id { get; protected internal set; }

    /// <summary>
    /// Pending in-process domain events raised by this entity.
    /// </summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>
    /// Pending cross-module integration events raised by this entity.
    /// </summary>
    public IReadOnlyCollection<IIntegrationEvent> IntegrationEvents => _integrationEvents.AsReadOnly();

    /// <summary>
    /// Initializes a new instance of the <see cref="Entity"/> class for ORM materialization or deferred ID assignment.
    /// </summary>
    protected Entity()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Entity"/> class with an explicit identifier.
    /// </summary>
    /// <param name="id">Entity identifier.</param>
    protected Entity(long id)
    {
        Id = id;
    }

    /// <summary>
    /// Records an in-process domain event to be dispatched before transaction commit.
    /// </summary>
    /// <param name="domainEvent">Domain event instance.</param>
    protected void AddDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// Records a cross-module integration event to be persisted in the transactional outbox.
    /// </summary>
    /// <param name="integrationEvent">Integration event instance.</param>
    protected void AddIntegrationEvent(IIntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        _integrationEvents.Add(integrationEvent);
    }

    /// <summary>
    /// Clears pending in-process domain events after collection.
    /// </summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// Clears pending cross-module integration events after outbox persistence.
    /// </summary>
    public void ClearIntegrationEvents() => _integrationEvents.Clear();

    /// <summary>
    /// Clears all pending domain and integration events.
    /// </summary>
    public void ClearEvents()
    {
        _domainEvents.Clear();
        _integrationEvents.Clear();
    }

    /// <summary>
    /// Restores integration events back into the entity buffer when a persistence attempt fails before commit.
    /// </summary>
    /// <param name="events">Previously captured integration events.</param>
    internal void RestoreIntegrationEvents(IEnumerable<IIntegrationEvent> events)
    {
        _integrationEvents.InsertRange(0, events);
    }
}
