namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Immutable metadata describing an active module mounted in the running host.
/// </summary>
/// <param name="Name">Unique module name.</param>
/// <param name="Schema">Owned PostgreSQL schema.</param>
/// <param name="Order">Startup migration and registration order.</param>
/// <param name="IsCore">Whether the module belongs to the mandatory system kernel.</param>
public sealed record ActiveModuleDescriptor(
    string Name,
    string Schema,
    int Order,
    bool IsCore);

/// <summary>
/// Read-only registry of modules actively mounted in the current host instance.
/// Enables modules and frontend bootstrap endpoints to adapt behavior when optional business modules are trimmed or disabled.
/// </summary>
public interface IModuleCatalog
{
    /// <summary>
    /// Ordered list of active modules mounted in the host.
    /// </summary>
    IReadOnlyList<ActiveModuleDescriptor> Modules { get; }

    /// <summary>
    /// Returns <c>true</c> if a module with the specified name is currently active.
    /// </summary>
    /// <param name="moduleName">Case-insensitive module name.</param>
    /// <returns><c>true</c> when active; otherwise <c>false</c>.</returns>
    bool IsEnabled(string moduleName);
}
