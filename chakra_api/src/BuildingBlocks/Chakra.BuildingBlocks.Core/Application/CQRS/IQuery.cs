using MediatR;

namespace Chakra.BuildingBlocks.Core.Application.CQRS;

/// <summary>
/// Marker interface for read-only queries.
/// </summary>
/// <typeparam name="TResponse">Response type.</typeparam>
public interface IQuery<out TResponse> : IRequest<TResponse>
{
}
