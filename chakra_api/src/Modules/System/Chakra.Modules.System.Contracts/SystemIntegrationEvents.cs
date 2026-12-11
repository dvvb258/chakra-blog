using Chakra.BuildingBlocks.Core.Events;

namespace Chakra.Modules.System.Contracts;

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
/// Integration event raised via the transactional outbox whenever a system configuration value changes.
/// </summary>
/// <param name="Key">Configuration key.</param>
/// <param name="Group">Logical configuration group.</param>
/// <param name="IsPublic">Whether the entry is publicly readable.</param>
/// <param name="ChangeType">Kind of mutation applied.</param>
/// <param name="Version">Optimistic concurrency version after mutation.</param>
/// <param name="Value">Current configuration value (null when deleted).</param>
[EventName("system.config_updated.v1")]
public sealed record SystemConfigUpdatedIntegrationEvent(
    string Key,
    string Group,
    bool IsPublic,
    SystemConfigChangeType ChangeType,
    int Version,
    string? Value = null) : IIntegrationEvent;

/// <summary>
/// Integration event published via the transactional outbox when a new user is created.
/// </summary>
/// <param name="UserId">Snowflake user ID.</param>
/// <param name="Username">Username.</param>
/// <param name="Nickname">Display nickname.</param>
[EventName("system.user_created.v1")]
public sealed record UserCreatedIntegrationEvent(
    long UserId,
    string Username,
    string Nickname) : IIntegrationEvent;

/// <summary>
/// Integration event published via the transactional outbox when a user account is disabled.
/// </summary>
/// <param name="UserId">Snowflake user ID.</param>
/// <param name="Username">Username.</param>
[EventName("system.user_disabled.v1")]
public sealed record UserDisabledIntegrationEvent(
    long UserId,
    string Username) : IIntegrationEvent;

/// <summary>
/// Integration event published via the transactional outbox when a user account is soft-deleted.
/// </summary>
/// <param name="UserId">Snowflake user ID.</param>
/// <param name="Username">Username.</param>
[EventName("system.user_deleted.v1")]
public sealed record UserDeletedIntegrationEvent(
    long UserId,
    string Username) : IIntegrationEvent;
