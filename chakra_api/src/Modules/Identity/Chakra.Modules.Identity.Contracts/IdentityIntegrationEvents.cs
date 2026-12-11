using Chakra.BuildingBlocks.Core.Events;

namespace Chakra.Modules.Identity.Contracts;

/// <summary>
/// Integration event published via the transactional outbox when a new user is created.
/// </summary>
/// <param name="UserId">Snowflake user ID.</param>
/// <param name="Username">Username.</param>
/// <param name="Nickname">Display nickname.</param>
[EventName("identity.user_created.v1")]
public sealed record UserCreatedIntegrationEvent(
    long UserId,
    string Username,
    string Nickname) : IIntegrationEvent;

/// <summary>
/// Integration event published via the transactional outbox when a user account is disabled.
/// </summary>
/// <param name="UserId">Snowflake user ID.</param>
/// <param name="Username">Username.</param>
[EventName("identity.user_disabled.v1")]
public sealed record UserDisabledIntegrationEvent(
    long UserId,
    string Username) : IIntegrationEvent;

/// <summary>
/// Integration event published via the transactional outbox when a user account is soft-deleted.
/// </summary>
/// <param name="UserId">Snowflake user ID.</param>
/// <param name="Username">Username.</param>
[EventName("identity.user_deleted.v1")]
public sealed record UserDeletedIntegrationEvent(
    long UserId,
    string Username) : IIntegrationEvent;
