using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Chakra.BuildingBlocks.Web.Modularity;

/// <summary>
/// Web-capable extension of <see cref="IChakraModule"/> for modules exposing HTTP controllers,
/// Minimal API endpoints, or module-specific middleware.
/// </summary>
public interface IWebChakraModule : IChakraModule
{
    /// <summary>
    /// Assembly containing MVC controllers exposed as an application part, or <c>null</c> if none.
    /// </summary>
    Assembly? ControllerAssembly => GetType().Assembly;

    /// <summary>
    /// Configures optional module-specific middleware or static mounts on the request pipeline.
    /// </summary>
    /// <param name="app">Application builder.</param>
    void ConfigureApp(IApplicationBuilder app)
    {
    }

    /// <summary>
    /// Maps optional Minimal API endpoints owned by this module.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder.</param>
    void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
