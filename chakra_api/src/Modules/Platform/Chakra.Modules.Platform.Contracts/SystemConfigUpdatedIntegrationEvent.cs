using Chakra.BuildingBlocks.Core.Events;

namespace Chakra.Modules.Platform.Contracts;

/// <summary>
/// Integration event raised via the transactional outbox whenever a platform configuration value is created or updated.
/// </summary>
/// <param name="Key">Updated configuration key.</param>
/// <param name="Group">Logical configuration group.</param>
/// <param name="IsPublic">Whether the entry is publicly readable.</param>
[EventName("platform.system_config_updated.v1")]
public sealed record SystemConfigUpdatedIntegrationEvent(
    string Key,
    string Group,
    bool IsPublic) : IIntegrationEvent;
