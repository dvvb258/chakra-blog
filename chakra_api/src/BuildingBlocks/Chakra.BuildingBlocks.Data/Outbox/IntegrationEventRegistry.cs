using System.Collections.Concurrent;
using System.Reflection;
using Chakra.BuildingBlocks.Core.Events;

namespace Chakra.BuildingBlocks.Data.Outbox;

/// <summary>
/// Bidirectional registry mapping stable <see cref="EventNameAttribute"/> names to <see cref="IIntegrationEvent"/> CLR types.
/// Prevents fragile <see cref="Type.AssemblyQualifiedName"/> persistence in the outbox.
/// </summary>
public sealed class IntegrationEventRegistry
{
    private readonly ConcurrentDictionary<string, Type> _nameToType = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Type, string> _typeToName = new();

    /// <summary>
    /// Scans the supplied assemblies and registers all concrete <see cref="IIntegrationEvent"/> types.
    /// </summary>
    /// <param name="assemblies">Assemblies to scan (typically module application and contract assemblies).</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when an integration event lacks <see cref="EventNameAttribute"/> or collides on an existing event name.
    /// </exception>
    public void RegisterFromAssemblies(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var type in assembly.GetTypes())
            {
                if (!type.IsClass || type.IsAbstract || !typeof(IIntegrationEvent).IsAssignableFrom(type))
                {
                    continue;
                }

                RegisterType(type);
            }
        }
    }

    /// <summary>
    /// Registers a single <see cref="IIntegrationEvent"/> CLR type.
    /// </summary>
    /// <param name="eventType">Integration event CLR type.</param>
    public void RegisterType(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);

        if (!typeof(IIntegrationEvent).IsAssignableFrom(eventType) || eventType.IsAbstract || !eventType.IsClass)
        {
            throw new ArgumentException($"Type '{eventType.FullName}' is not a concrete IIntegrationEvent.", nameof(eventType));
        }

        var attr = eventType.GetCustomAttribute<EventNameAttribute>(inherit: false)
            ?? throw new InvalidOperationException(
                $"Integration event '{eventType.FullName}' must declare [{nameof(EventNameAttribute)}].");

        if (_nameToType.TryGetValue(attr.Name, out var existingType) && existingType != eventType)
        {
            throw new InvalidOperationException(
                $"Duplicate [EventName(\"{attr.Name}\")] declared on '{eventType.FullName}' and '{existingType.FullName}'.");
        }

        _nameToType[attr.Name] = eventType;
        _typeToName[eventType] = attr.Name;
    }

    /// <summary>
    /// Resolves the stable contract name for a concrete integration event type.
    /// </summary>
    /// <param name="eventType">Integration event CLR type.</param>
    /// <returns>Stable event contract name.</returns>
    public string GetEventName(Type eventType)
    {
        if (_typeToName.TryGetValue(eventType, out var cachedName))
        {
            return cachedName;
        }

        RegisterType(eventType);
        return _typeToName[eventType];
    }

    /// <summary>
    /// Resolves the CLR type for a stored outbox event contract name.
    /// </summary>
    /// <param name="eventName">Stable event contract name.</param>
    /// <returns>Corresponding CLR type, or <c>null</c> if unregistered.</returns>
    public Type? ResolveType(string eventName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        return _nameToType.GetValueOrDefault(eventName);
    }
}
