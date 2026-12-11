using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Extensions;
using Chakra.BuildingBlocks.Web.Modularity;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Contracts;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Chakra.Modules.Identity.Infrastructure.Seeding;
using Chakra.Modules.Identity.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.Modules.Identity;

/// <summary>
/// Identity module registration (<c>Order = 30</c>, <c>Schema = identity</c>).
/// Provides authentication, rotating refresh tokens, RBAC users/roles/menus/permissions,
/// cached <see cref="IUserAccessValidator"/> and <see cref="IPermissionChecker"/>, and startup seed aggregation.
/// </summary>
public sealed class IdentityModule : IWebChakraModule
{
    /// <inheritdoc />
    public string Name => "Identity";

    /// <inheritdoc />
    public string Schema => "identity";

    /// <inheritdoc />
    public int Order => 30;

    /// <inheritdoc />
    public IEnumerable<Assembly> ApplicationAssemblies => [typeof(IdentityModule).Assembly];

    /// <inheritdoc />
    public IEnumerable<Assembly> ContractAssemblies => [typeof(IUserLookupService).Assembly];

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext>(configuration, Schema, Order);

        services.AddOptions<IdentityJwtOptions>()
            .Bind(configuration.GetSection(IdentityJwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddScoped<IUserAccessValidator, UserAccessValidator>();
        services.AddScoped<IPermissionChecker, PermissionChecker>();
        services.AddScoped<IIdentityCacheInvalidator, IdentityCacheInvalidator>();
        services.AddScoped<IUserLookupService, UserLookupService>();

        services.AddSingleton<IPermissionDefinitionProvider, IdentityPermissionProvider>();
        services.AddSingleton<IMenuSeedProvider, IdentityMenuSeedProvider>();
        services.AddScoped<IDataSeeder, IdentityDataSeeder>();
    }
}
