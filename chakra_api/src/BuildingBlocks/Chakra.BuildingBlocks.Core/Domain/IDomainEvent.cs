using MediatR;

namespace Chakra.BuildingBlocks.Core.Domain;

/// <summary>
/// Marker interface for in-process domain events dispatched within the same persistence transaction.
/// </summary>
public interface IDomainEvent : INotification
{
}
