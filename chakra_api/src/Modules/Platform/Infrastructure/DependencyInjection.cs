using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Application;
using Platform.Application.Common;
using Platform.Infrastructure.Services;

namespace Platform.Infrastructure;

/// <summary>
/// Registers Platform module services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds Platform application services and storage providers.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddPlatformModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformApplication();

        services.Configure<StorageSettings>(configuration.GetSection(StorageSettings.SectionName));
        services.Configure<LocalStorageSettings>(configuration.GetSection(LocalStorageSettings.SectionName));
        services.Configure<S3StorageSettings>(options =>
        {
            var s3Section = configuration.GetSection("Storage:S3").Exists()
                ? configuration.GetSection("Storage:S3")
                : configuration.GetSection(S3StorageSettings.SectionName);
            s3Section.Bind(options);
        });

        var storageProvider = configuration["Storage:Provider"] ?? "Local";
        if (storageProvider.Equals("S3", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IStorageService, S3StorageService>();
        }
        else
        {
            services.AddScoped<IStorageService, LocalStorageService>();
        }

        return services;
    }
}
