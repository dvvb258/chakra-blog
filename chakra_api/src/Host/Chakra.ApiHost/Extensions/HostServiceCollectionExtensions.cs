using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Common;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Options;
using Chakra.BuildingBlocks.Data.Migrations;
using Chakra.BuildingBlocks.Data.Providers.PostgreSql;
using Chakra.BuildingBlocks.Web.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using StackExchange.Redis;

namespace Chakra.ApiHost.Extensions;

/// <summary>
/// Host-level dependency injection extensions for options validation, CORS, JWT authentication,
/// rate limiting, and health checks.
/// </summary>
public static class HostServiceCollectionExtensions
{
    /// <summary>
    /// Rate limiter policy name protecting sensitive auth endpoints (login, refresh token).
    /// </summary>
    public const string AuthRateLimitPolicy = "auth-ip-limit";

    /// <summary>
    /// Registers strongly typed options with fail-fast startup validation.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddHostOptions(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<SnowflakeOptions>()
            .Bind(configuration.GetSection(SnowflakeOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        return services;
    }

    /// <summary>
    /// Configures CORS only when explicit origins are configured via <c>Cors:AllowedOrigins</c>
    /// or the <c>CORS_ALLOWED_ORIGINS</c> environment variable.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns><c>true</c> if valid CORS origins were configured; otherwise <c>false</c>.</returns>
    public static bool AddHostCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = ResolveCorsOrigins(configuration);
        if (origins.Length == 0)
        {
            return false;
        }

        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy.WithOrigins(origins)
                    .AllowCredentials()
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    .WithExposedHeaders("Authorization", TraceContextMiddleware.TraceIdHeaderName);
            });
        });

        return true;
    }

    /// <summary>
    /// Configures JWT Bearer authentication with real-time <see cref="IUserAccessValidator"/> checks
    /// and unified <see cref="ApiResult{T}"/> responses on 401/403 failures.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddHostAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtSettings = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (ConfigurationSecrets.IsPlaceholder(jwtSettings.Secret) || jwtSettings.Secret.Length < 32)
        {
            throw new InvalidOperationException(
                "JwtSettings:Secret must be configured with a non-placeholder key of at least 32 characters.");
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var validator = context.HttpContext.RequestServices.GetService<IUserAccessValidator>();
                        if (validator is null)
                        {
                            context.Fail("User access validator service is not configured.");
                            return;
                        }

                        var userIdRaw = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);

                        if (!long.TryParse(userIdRaw, out var userId) || userId <= 0)
                        {
                            context.Fail("Invalid subject claim.");
                            return;
                        }

                        var iatMsRaw = context.Principal?.FindFirstValue("iat_ms");
                        DateTimeOffset issuedAt;
                        if (long.TryParse(iatMsRaw, out var iatMs))
                        {
                            issuedAt = DateTimeOffset.FromUnixTimeMilliseconds(iatMs);
                        }
                        else
                        {
                            var iatRaw = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Iat);
                            issuedAt = long.TryParse(iatRaw, out var iatSeconds)
                                ? DateTimeOffset.FromUnixTimeSeconds(iatSeconds)
                                : DateTimeOffset.MinValue;
                        }

                        var isValid = await validator.ValidateAsync(
                            userId,
                            issuedAt,
                            context.HttpContext.RequestAborted);

                        if (!isValid)
                        {
                            context.Fail("Token has been revoked or user account is disabled.");
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        var traceId = context.HttpContext.Items[TraceContextMiddleware.TraceIdItemKey] as string
                            ?? context.HttpContext.TraceIdentifier;
                        var timeProvider = context.HttpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;

                        await context.Response.WriteAsJsonAsync(
                            ApiResult<object?>.Fail(
                                "Authentication is required or token is invalid.",
                                StatusCodes.Status401Unauthorized,
                                traceId,
                                "AUTH.UNAUTHORIZED",
                                timestamp: timeProvider.GetUtcNow()),
                            context.HttpContext.RequestAborted);
                    },
                    OnForbidden = async context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        var traceId = context.HttpContext.Items[TraceContextMiddleware.TraceIdItemKey] as string
                            ?? context.HttpContext.TraceIdentifier;
                        var timeProvider = context.HttpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;

                        await context.Response.WriteAsJsonAsync(
                            ApiResult<object?>.Fail(
                                "You do not have permission to access this resource.",
                                StatusCodes.Status403Forbidden,
                                traceId,
                                "AUTH.FORBIDDEN",
                                timestamp: timeProvider.GetUtcNow()),
                            context.HttpContext.RequestAborted);
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());
        return services;
    }

    /// <summary>
    /// Configures IP-partitioned rate limiting with unified HTTP 429 <see cref="ApiResult{T}"/> responses.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddHostRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                var traceId = context.HttpContext.Items[TraceContextMiddleware.TraceIdItemKey] as string
                    ?? context.HttpContext.TraceIdentifier;
                var timeProvider = context.HttpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;

                await context.HttpContext.Response.WriteAsJsonAsync(
                    ApiResult<object?>.Fail(
                        "Too many requests. Please slow down and try again later.",
                        StatusCodes.Status429TooManyRequests,
                        traceId,
                        "SYSTEM.RATE_LIMITED",
                        timestamp: timeProvider.GetUtcNow()),
                    cancellationToken);
            };

            options.AddPolicy(AuthRateLimitPolicy, httpContext =>
            {
                var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: clientIp,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0,
                    });
            });
        });

        return services;
    }

    /// <summary>
    /// Registers liveness and readiness health checks (PostgreSQL and optional Redis connectivity).
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddHostHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
            .AddCheck<PostgresReadinessHealthCheck>("postgresql", tags: ["ready"])
            .AddCheck<RedisReadinessHealthCheck>("redis", tags: ["ready"]);

        return services;
    }

    private static string[] ResolveCorsOrigins(IConfiguration configuration)
    {
        var envOrigins = configuration["CORS_ALLOWED_ORIGINS"];
        if (!string.IsNullOrWhiteSpace(envOrigins))
        {
            return envOrigins
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Select(o => o.Trim())
            .ToArray();
    }

    private sealed class PostgresReadinessHealthCheck : IHealthCheck
    {
        private readonly IServiceProvider _serviceProvider;

        public PostgresReadinessHealthCheck(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var registry = _serviceProvider.GetService<NpgsqlDataSourceRegistry>();
            var defaultDataSource = registry?.DefaultDataSource ?? _serviceProvider.GetService<NpgsqlDataSource>();
            if (defaultDataSource is null)
            {
                return HealthCheckResult.Unhealthy("PostgreSQL connection string is not configured.");
            }

            try
            {
                var dataSources = new List<(string Name, NpgsqlDataSource DataSource)>
                {
                    (NpgsqlDataSourceRegistry.DefaultConnectionName, defaultDataSource),
                };

                if (registry is not null)
                {
                    var registrations = _serviceProvider.GetServices<ModuleDbContextRegistration>();
                    foreach (var connectionName in registrations
                        .Select(r => r.ConnectionName)
                        .Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        var candidate = registry.GetDataSourceOrNull(connectionName);
                        if (candidate is not null && dataSources.All(x => !ReferenceEquals(x.DataSource, candidate)))
                        {
                            dataSources.Add((connectionName, candidate));
                        }
                    }
                }

                foreach (var (_, dataSource) in dataSources)
                {
                    await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
                    await using var command = connection.CreateCommand();
                    command.CommandText = "SELECT 1;";
                    await command.ExecuteScalarAsync(cancellationToken);
                }

                return HealthCheckResult.Healthy();
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy("PostgreSQL connectivity check failed.", ex);
            }
        }
    }

    private sealed class RedisReadinessHealthCheck : IHealthCheck
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IConfiguration _configuration;

        public RedisReadinessHealthCheck(IServiceProvider serviceProvider, IConfiguration configuration)
        {
            _serviceProvider = serviceProvider;
            _configuration = configuration;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            if (!_configuration.GetValue<bool>("Redis:Enabled"))
            {
                return HealthCheckResult.Healthy("Redis is disabled.");
            }

            var multiplexer = _serviceProvider.GetService<IConnectionMultiplexer>();
            if (multiplexer is null || !multiplexer.IsConnected)
            {
                return HealthCheckResult.Unhealthy("Redis connection multiplexer is not connected.");
            }

            try
            {
                await multiplexer.GetDatabase().PingAsync();
                return HealthCheckResult.Healthy();
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy("Redis connectivity check failed.", ex);
            }
        }
    }
}
