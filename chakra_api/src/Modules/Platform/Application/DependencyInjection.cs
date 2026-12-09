using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Application;

/// <summary>
/// Registers Platform application-layer services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds Platform FluentValidation validators.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddPlatformApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        return services;
    }
}
