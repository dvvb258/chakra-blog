namespace SharedKernel.Domain;

/// <summary>
/// Base class for domain entities with Snowflake ID, audit timestamps, optimistic concurrency version, and soft delete.
/// </summary>
public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>
    /// Entity Snowflake identifier.
    /// </summary>
    public long Id { get; protected set; }

    /// <summary>
    /// Creation timestamp (UTC).
    /// </summary>
    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;

    /// <summary>
    /// Last modification timestamp (UTC).
    /// </summary>
    public DateTime? UpdatedAt { get; protected set; }

    /// <summary>
    /// Optimistic concurrency revision version.
    /// </summary>
    public int Version { get; protected set; }

    /// <summary>
    /// Indicates whether the entity is soft-deleted.
    /// </summary>
    public bool IsDeleted { get; protected set; }

    /// <summary>
    /// Soft-deletion timestamp (UTC).
    /// </summary>
    public DateTime? DeletedAt { get; protected set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Entity"/> class.
    /// </summary>
    protected Entity()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Entity"/> class with a known identifier.
    /// </summary>
    /// <param name="id">Entity identifier.</param>
    protected Entity(long id)
    {
        Id = id;
    }

    /// <summary>
    /// Marks the entity as soft-deleted.
    /// </summary>
    public virtual void MarkAsDeleted()
    {
        IsDeleted = true;
        DeletedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Restores a soft-deleted entity.
    /// </summary>
    public virtual void Restore()
    {
        IsDeleted = false;
        DeletedAt = null;
    }

    /// <summary>
    /// Updates <see cref="UpdatedAt"/> to the current UTC time.
    /// </summary>
    public void SetUpdatedAt()
    {
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Increments the optimistic concurrency <see cref="Version"/>.
    /// </summary>
    public void IncrementVersion()
    {
        Version++;
    }

    /// <summary>
    /// Returns pending domain events raised by this entity.
    /// </summary>
    /// <returns>Read-only collection of domain events.</returns>
    public IReadOnlyCollection<IDomainEvent> GetDomainEvents() => _domainEvents.AsReadOnly();

    /// <summary>
    /// Clears all pending domain events after dispatch.
    /// </summary>
    public void ClearDomainEvents()
    {
        _domainEvents.Clear();
    }

    /// <summary>
    /// Records a domain event to be dispatched when changes are persisted.
    /// </summary>
    /// <param name="domainEvent">Domain event instance.</param>
    protected void AddDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }
}
