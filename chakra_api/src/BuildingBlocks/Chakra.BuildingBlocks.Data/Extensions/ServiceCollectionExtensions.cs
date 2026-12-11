using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Dapper;
using Chakra.BuildingBlocks.Data.Interceptors;
using Chakra.BuildingBlocks.Data.Migrations;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.BuildingBlocks.Data.Providers.PostgreSql;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Chakra.BuildingBlocks.Data.Extensions;

/// <summary>
/// Dependency injection extensions for the ChakraCore data access foundation.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers shared PostgreSQL data source registry, Dapper snake_case mapping, distributed lock,
    /// outbox infrastructure, and scoped persistence interceptors.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddBuildingBlocksData(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        DefaultTypeMap.MatchNamesWithUnderscores = true;

        services.TryAddSingleton(sp => new NpgsqlDataSourceRegistry(sp.GetRequiredService<IConfiguration>()));
        services.TryAddSingleton(sp =>
        {
            var registry = sp.GetRequiredService<NpgsqlDataSourceRegistry>();
            return registry.DefaultDataSource
                ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be configured.");
        });

        services.TryAddSingleton<IDbConnectionFactory, NpgsqlConnectionFactory>();
        services.TryAddSingleton<OutboxWakeupChannel>();
        services.TryAddSingleton<IntegrationEventRegistry>();
        services.TryAddSingleton<IDistributedLock, PgDistributedLock>();
        services.TryAddTransient<ModuleMigrator>();

        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Register persistence interceptors as Scoped to match DbContext and scoped IPublisher/ICurrentUser lifetimes.
        services.TryAddScoped<DomainEventInterceptor>();
        services.TryAddScoped<AuditableEntityInterceptor>();
        services.TryAddScoped<OutboxSaveChangesInterceptor>();

        return services;
    }

    /// <summary>
    /// Registers a module <see cref="ModuleDbContext"/> with standardized PostgreSQL options,
    /// snake_case naming conventions, and the fixed-order scoped interceptor pipeline,
    /// without exposing driver-specific types to module assemblies.
    /// </summary>
    /// <typeparam name="TDbContext">Module <see cref="ModuleDbContext"/> type.</typeparam>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="schema">Owned PostgreSQL schema.</param>
    /// <param name="order">Startup migration order (lower runs first).</param>
    /// <param name="connectionName">Optional connection string name (falls back to <c>DefaultConnection</c>).</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddModuleDbContext<TDbContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema,
        int order = 100,
        string connectionName = NpgsqlDataSourceRegistry.DefaultConnectionName)
        where TDbContext : ModuleDbContext
    {
        return services.AddPostgresModuleDbContext<TDbContext>(
            configuration,
            schema,
            order,
            npgsqlOptionsAction: null,
            connectionName: connectionName);
    }

    /// <summary>
    /// Registers a module <see cref="ModuleDbContext"/> with optional PostgreSQL-specific Npgsql customization.
    /// Never uses <c>AddDbContextPool</c> because interceptors depend on scoped services.
    /// </summary>
    /// <typeparam name="TDbContext">Module <see cref="ModuleDbContext"/> type.</typeparam>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="schema">Owned PostgreSQL schema.</param>
    /// <param name="order">Startup migration order (lower runs first).</param>
    /// <param name="npgsqlOptionsAction">Optional Npgsql builder customization.</param>
    /// <param name="connectionName">Optional connection string name (falls back to <c>DefaultConnection</c>).</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddPostgresModuleDbContext<TDbContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema,
        int order = 100,
        Action<NpgsqlDbContextOptionsBuilder>? npgsqlOptionsAction = null,
        string connectionName = NpgsqlDataSourceRegistry.DefaultConnectionName)
        where TDbContext : ModuleDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        var effectiveConnectionName = string.IsNullOrWhiteSpace(connectionName)
            ? NpgsqlDataSourceRegistry.DefaultConnectionName
            : connectionName.Trim();

        var configuredConn = configuration.GetConnectionString(effectiveConnectionName);
        var defaultConn = configuration.GetConnectionString(NpgsqlDataSourceRegistry.DefaultConnectionName);
        var fallbackConnectionString = !string.IsNullOrWhiteSpace(configuredConn) ? configuredConn : defaultConn;

        if (string.IsNullOrWhiteSpace(fallbackConnectionString))
        {
            throw new InvalidOperationException(
                $"ConnectionStrings:{effectiveConnectionName} (or fallback ConnectionStrings:{NpgsqlDataSourceRegistry.DefaultConnectionName}) must be configured.");
        }

        services.AddSingleton(new ModuleDbContextRegistration(typeof(TDbContext), schema, order, effectiveConnectionName));

        services.AddDbContext<TDbContext>((sp, options) =>
        {
            var registry = sp.GetService<NpgsqlDataSourceRegistry>();
            var dataSource = registry?.GetDataSourceOrNull(effectiveConnectionName)
                ?? (string.Equals(effectiveConnectionName, NpgsqlDataSourceRegistry.DefaultConnectionName, StringComparison.OrdinalIgnoreCase)
                    ? sp.GetService<NpgsqlDataSource>()
                    : null);

            if (dataSource is not null)
            {
                options.UseNpgsql(dataSource, npgsql =>
                {
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", schema);
                    npgsql.MigrationsAssembly(typeof(TDbContext).Assembly.FullName);
                    npgsqlOptionsAction?.Invoke(npgsql);
                });
            }
            else
            {
                options.UseNpgsql(fallbackConnectionString, npgsql =>
                {
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", schema);
                    npgsql.MigrationsAssembly(typeof(TDbContext).Assembly.FullName);
                    npgsqlOptionsAction?.Invoke(npgsql);
                });
            }

            options
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventInterceptor>(),
                    sp.GetRequiredService<AuditableEntityInterceptor>(),
                    sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });

        return services;
    }
}
