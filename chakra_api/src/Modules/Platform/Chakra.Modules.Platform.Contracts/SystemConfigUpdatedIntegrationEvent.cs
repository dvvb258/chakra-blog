using Chakra.BuildingBlocks.Core.Events;

namespace Chakra.Modules.Platform.Contracts;

/// <summary>
/// Change operation captured by <see cref="SystemConfigUpdatedIntegrationEvent"/>.
/// </summary>
public enum SystemConfigChangeType
{
    /// <summary>Configuration entry was created.</summary>
    Created = 1,

    /// <summary>Configuration entry was updated.</summary>
    Updated = 2,

    /// <summary>Configuration entry was soft-deleted.</summary>
    Deleted = 3,
}

/// <summary>
/// Integration event raised via the transactional outbox whenever a platform configuration value changes.
/// </summary>
/// <param name="Key">Configuration key.</param>
/// <param name="Group">Logical configuration group.</param>
/// <param name="IsPublic">Whether the entry is publicly readable.</param>
/// <param name="ChangeType">Kind of mutation applied.</param>
/// <param name="Version">Optimistic concurrency version after mutation.</param>
/// <param name="Value">Current configuration value (null when deleted).</param>
[EventName("platform.system_config_updated.v1")]
public sealed record SystemConfigUpdatedIntegrationEvent(
    string Key,
    string Group,
    bool IsPublic,
    SystemConfigChangeType ChangeType,
    int Version,
    string? Value = null) : IIntegrationEvent;
