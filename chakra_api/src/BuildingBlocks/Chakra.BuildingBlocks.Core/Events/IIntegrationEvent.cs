using MediatR;

namespace Chakra.BuildingBlocks.Core.Events;

/// <summary>
/// Marker interface for cross-module integration events persisted via the transactional outbox.
/// Implementations must declare <see cref="EventNameAttribute"/>.
/// </summary>
public interface IIntegrationEvent : INotification
{
}
