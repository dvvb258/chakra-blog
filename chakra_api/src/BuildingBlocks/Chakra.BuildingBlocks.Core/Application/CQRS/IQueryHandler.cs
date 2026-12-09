using MediatR;

namespace Chakra.BuildingBlocks.Core.Application.CQRS;

/// <summary>
/// Handler contract for read-only queries.
/// </summary>
/// <typeparam name="TQuery">Query type.</typeparam>
/// <typeparam name="TResponse">Response type.</typeparam>
public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
}
