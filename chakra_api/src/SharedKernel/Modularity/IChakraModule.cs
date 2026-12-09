using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Modularity;

/// <summary>
/// Self-registration contract implemented by every platform and business module.
/// </summary>
public interface IChakraModule
{
    /// <summary>
    /// Unique module name (e.g., Platform, Identity, Logging).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Assembly containing MVC controllers exposed by this module.
    /// </summary>
    Assembly ControllerAssembly => GetType().Assembly;

    /// <summary>
    /// Assembly containing MediatR handlers and FluentValidation validators.
    /// </summary>
    Assembly ApplicationAssembly => GetType().Assembly;

    /// <summary>
    /// Registers module services, data access, and configuration bindings.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}
