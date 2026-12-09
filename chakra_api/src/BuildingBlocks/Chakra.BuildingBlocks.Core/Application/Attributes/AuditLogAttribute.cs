namespace Chakra.BuildingBlocks.Core.Application.Attributes;

/// <summary>
/// Explicitly enables or customizes audit logging on a MediatR request (such as a sensitive query).
/// Write commands implementing <see cref="CQRS.ICommandMarker"/> are audited automatically.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class AuditLogAttribute : Attribute
{
    /// <summary>
    /// Optional human-readable action label for the audit record.
    /// </summary>
    public string? ActionName { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLogAttribute"/> class.
    /// </summary>
    /// <param name="actionName">Optional action label.</param>
    public AuditLogAttribute(string? actionName = null)
    {
        ActionName = actionName;
    }
}
