using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Host-agnostic module registration contract free of ASP.NET Core dependencies.
/// Implemented by every platform and business module.
/// </summary>
public interface IChakraModule
{
    /// <summary>
    /// Unique module name (e.g., <c>Platform</c>, <c>Identity</c>, <c>Logging</c>).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Dedicated PostgreSQL schema owned by this module (e.g., <c>platform</c>, <c>identity</c>).
    /// </summary>
    string Schema { get; }

    /// <summary>
    /// Startup, migration, and seeding execution order (lower runs first).
    /// </summary>
    int Order => 100;

    /// <summary>
    /// Indicates whether this module is part of the mandatory system kernel
    /// (<c>Platform</c>, <c>Logging</c>, <c>Identity</c>) that cannot be disabled at runtime.
    /// </summary>
    bool IsCore => false;

    /// <summary>
    /// Assemblies scanned for MediatR handlers and FluentValidation validators.
    /// </summary>
    IEnumerable<Assembly> ApplicationAssemblies => [GetType().Assembly];

    /// <summary>
    /// Public <c>*.Contracts</c> assemblies exposed by this module for integration event discovery.
    /// </summary>
    IEnumerable<Assembly> ContractAssemblies => [];

    /// <summary>
    /// Registers module services, persistence contexts, and configuration bindings.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}
