namespace ApiHost.Extensions;

/// <summary>
/// Dependency injection extensions for host-level infrastructure services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Configures CORS using <c>Cors:AllowedOrigins</c> from application configuration.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddAppCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                if (origins.Length > 0)
                {
                    policy.WithOrigins(origins)
                          .AllowCredentials();
                }

                policy.AllowAnyMethod()
                      .AllowAnyHeader()
                      .WithExposedHeaders("Authorization", "X-Trace-Id");
            });
        });

        return services;
    }
}
