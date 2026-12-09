using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Platform.Application;
using Platform.Application.Common;
using Platform.Infrastructure.Services;

namespace Platform.Infrastructure;

/// <summary>
/// Registers Platform module services and HTTP static storage middleware.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds Platform application services and fail-fast validated storage providers.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddPlatformModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformApplication();

        services.AddOptions<StorageSettings>()
            .Bind(configuration.GetSection(StorageSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var provider = configuration["Storage:Provider"] ?? "Local";

        if (provider.Equals("S3", StringComparison.OrdinalIgnoreCase))
        {
            services.AddOptions<S3StorageSettings>()
                .Bind(configuration.GetSection(S3StorageSettings.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddSingleton<IAmazonS3>(sp =>
            {
                var s3 = sp.GetRequiredService<IOptions<S3StorageSettings>>().Value;
                var credentials = new BasicAWSCredentials(s3.AccessKey.Trim(), s3.SecretKey.Trim());
                var config = new AmazonS3Config
                {
                    ServiceURL = s3.ServiceUrl.Trim(),
                    AuthenticationRegion = s3.Region.Trim(),
                    ForcePathStyle = s3.ForcePathStyle,
                };
                return new AmazonS3Client(credentials, config);
            });

            services.AddSingleton<IStorageService, S3StorageService>();
        }
        else if (provider.Equals("Local", StringComparison.OrdinalIgnoreCase))
        {
            services.AddOptions<LocalStorageSettings>()
                .Bind(configuration.GetSection(LocalStorageSettings.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddScoped<IStorageService, LocalStorageService>();
        }
        else
        {
            throw new InvalidOperationException(
                $"Unsupported Storage:Provider value '{provider}'. Expected 'Local' or 'S3'.");
        }

        return services;
    }

    /// <summary>
    /// Serves local uploaded files as static assets when <c>Storage:Provider</c> is set to <c>Local</c>.
    /// </summary>
    /// <param name="app">Web application instance.</param>
    /// <returns>The same <see cref="WebApplication"/> instance.</returns>
    public static WebApplication UsePlatformStorage(this WebApplication app)
    {
        var storage = app.Services.GetRequiredService<IOptions<StorageSettings>>().Value;
        if (!storage.Provider.Equals("Local", StringComparison.OrdinalIgnoreCase))
        {
            return app;
        }

        var local = app.Services.GetRequiredService<IOptions<LocalStorageSettings>>().Value;
        var physicalRoot = local.ResolvePhysicalRoot(app.Environment.ContentRootPath);
        Directory.CreateDirectory(physicalRoot);

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(physicalRoot),
            RequestPath = new PathString(local.GetNormalizedRequestPath()),
            OnPrepareResponse = ctx =>
            {
                // Prevent browsers from MIME-sniffing user-uploaded assets.
                ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            },
        });

        return app;
    }
}
