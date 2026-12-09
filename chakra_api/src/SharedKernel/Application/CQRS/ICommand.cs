using MediatR;

namespace SharedKernel.Application.CQRS;

/// <summary>
/// Marker interface for write commands returning a response.
/// </summary>
/// <typeparam name="TResponse">Response type.</typeparam>
public interface ICommand<out TResponse> : IRequest<TResponse>
{
}

/// <summary>
/// Marker interface for write commands without a return payload.
/// </summary>
public interface ICommand : IRequest
{
}
