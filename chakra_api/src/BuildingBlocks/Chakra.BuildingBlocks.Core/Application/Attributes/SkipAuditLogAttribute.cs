namespace Chakra.BuildingBlocks.Core.Application.Attributes;

/// <summary>
/// Explicitly skips automatic audit logging on high-frequency commands (such as counters or heartbeats).
/// Takes precedence over <see cref="CQRS.ICommandMarker"/> and <see cref="AuditLogAttribute"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class SkipAuditLogAttribute : Attribute
{
}
