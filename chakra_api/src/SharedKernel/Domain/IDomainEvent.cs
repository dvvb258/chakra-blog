using MediatR;

namespace SharedKernel.Domain;

/// <summary>
/// Marker interface for domain events dispatched via MediatR or Outbox.
/// </summary>
public interface IDomainEvent : INotification
{
}
