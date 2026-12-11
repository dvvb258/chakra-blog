using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Extensions;
using Chakra.BuildingBlocks.Web.Modularity;
using Chakra.Modules.Platform.Contracts;
using Chakra.Modules.Platform.Infrastructure.BackgroundJobs;
using Chakra.Modules.Platform.Infrastructure.Persistence;
using Chakra.Modules.Platform.Infrastructure.Seeding;
using Chakra.Modules.Platform.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.Modules.Platform;

/// <summary>
/// Platform module registration (<c>Order = 10</c>, <c>Schema = platform</c>).
/// Owns <c>platform.outbox_messages</c>, system configurations, and outbox processing.
/// </summary>
public sealed class PlatformModule : IWebChakraModule
{
    /// <inheritdoc />
    public string Name => "Platform";

    /// <inheritdoc />
    public string Schema => "platform";

    /// <inheritdoc />
    public int Order => 10;

    /// <inheritdoc />
    public IEnumerable<Assembly> ApplicationAssemblies => [typeof(PlatformModule).Assembly];

    /// <inheritdoc />
    public IEnumerable<Assembly> ContractAssemblies => [typeof(IConfigReader).Assembly];

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PlatformDbContext>(configuration, Schema, Order);

        services.AddScoped<IConfigReader, ConfigReaderService>();

        services.AddSingleton<IPermissionDefinitionProvider, PlatformPermissionProvider>();
        services.AddSingleton<IMenuSeedProvider, PlatformMenuSeedProvider>();
        services.AddScoped<IDataSeeder, PlatformDataSeeder>();

        services.AddHostedService<OutboxProcessorHostedService>();
        services.AddHostedService<OutboxCleanupHostedService>();
    }
}
