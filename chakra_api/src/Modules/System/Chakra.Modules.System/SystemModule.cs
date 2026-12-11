using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Extensions;
using Chakra.BuildingBlocks.Web.Modularity;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Infrastructure.BackgroundJobs;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Seeding;
using Chakra.Modules.System.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.Modules.System;

/// <summary>
/// Unified System kernel module registration (<c>Order = 10</c>, <c>Schema = system</c>).
/// Provides authentication, rotating refresh tokens, RBAC users/roles/menus/permissions,
/// system configuration CRUD, <c>system.outbox_messages</c> processing, and startup seed aggregation.
/// </summary>
public sealed class SystemModule : IWebChakraModule
{
    /// <inheritdoc />
    public string Name => "System";

    /// <inheritdoc />
    public string Schema => "system";

    /// <inheritdoc />
    public int Order => 10;

    /// <inheritdoc />
    public bool IsCore => true;

    /// <inheritdoc />
    public IEnumerable<Assembly> ApplicationAssemblies => [typeof(SystemModule).Assembly];

    /// <inheritdoc />
    public IEnumerable<Assembly> ContractAssemblies => [typeof(IUserLookupService).Assembly];

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SystemDbContext>(configuration, Schema, Order);

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddScoped<IConfigReader, ConfigReaderService>();
        services.AddScoped<IUserAccessValidator, UserAccessValidator>();
        services.AddScoped<IPermissionChecker, PermissionChecker>();
        services.AddScoped<IIdentityCacheInvalidator, IdentityCacheInvalidator>();
        services.AddScoped<IUserLookupService, UserLookupService>();

        services.AddSingleton<IPermissionDefinitionProvider, SystemPermissionProvider>();
        services.AddSingleton<IMenuSeedProvider, SystemMenuSeedProvider>();
        services.AddScoped<IDataSeeder, SystemDataSeeder>();

        services.AddHostedService<OutboxProcessorHostedService>();
        services.AddHostedService<OutboxCleanupHostedService>();
        services.AddHostedService<RefreshTokenCleanupHostedService>();
    }
}
