namespace Chakra.BuildingBlocks.Core.Domain;

/// <summary>
/// Full auditable entity base class with UTC audit metadata, soft-delete tracking, and optimistic concurrency token.
/// Audit timestamps and actor IDs are populated automatically by the persistence interceptor using <see cref="TimeProvider"/>.
/// </summary>
public abstract class AuditableEntity : Entity
{
    /// <summary>
    /// Creation timestamp in UTC.
    /// </summary>
    public DateTimeOffset CreatedAt { get; internal set; }

    /// <summary>
    /// Identifier of the user who created the entity, if authenticated.
    /// </summary>
    public long? CreatedBy { get; internal set; }

    /// <summary>
    /// Last modification timestamp in UTC.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; internal set; }

    /// <summary>
    /// Identifier of the user who last modified the entity, if authenticated.
    /// </summary>
    public long? UpdatedBy { get; internal set; }

    /// <summary>
    /// Indicates whether the entity has been soft-deleted.
    /// </summary>
    public bool IsDeleted { get; protected set; }

    /// <summary>
    /// Soft-deletion timestamp in UTC.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; internal set; }

    /// <summary>
    /// Identifier of the user who soft-deleted the entity, if authenticated.
    /// </summary>
    public long? DeletedBy { get; internal set; }

    /// <summary>
    /// Optimistic concurrency version incremented on modification.
    /// </summary>
    public int Version { get; internal set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditableEntity"/> class.
    /// </summary>
    protected AuditableEntity()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditableEntity"/> class with an explicit identifier.
    /// </summary>
    /// <param name="id">Entity identifier.</param>
    protected AuditableEntity(long id)
        : base(id)
    {
    }

    /// <summary>
    /// Marks the entity as soft-deleted. Deletion timestamp and actor are filled on save.
    /// </summary>
    public virtual void SoftDelete()
    {
        IsDeleted = true;
    }

    /// <summary>
    /// Restores a previously soft-deleted entity.
    /// </summary>
    public virtual void Restore()
    {
        IsDeleted = false;
        DeletedAt = null;
        DeletedBy = null;
    }
}
