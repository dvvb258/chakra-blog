namespace Chakra.BuildingBlocks.Core.Events;

/// <summary>
/// Assigns a stable, refactor-safe contract name to an integration event persisted in the outbox.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class EventNameAttribute : Attribute
{
    /// <summary>
    /// Stable event contract identifier (e.g., <c>identity.user_disabled.v1</c>).
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventNameAttribute"/> class.
    /// </summary>
    /// <param name="name">Stable event contract name.</param>
    public EventNameAttribute(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }
}
