using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Extensions;
using Chakra.BuildingBlocks.Web.Modularity;
using Chakra.Modules.Logging.Infrastructure.BackgroundJobs;
using Chakra.Modules.Logging.Infrastructure.Persistence;
using Chakra.Modules.Logging.Infrastructure.Seeding;
using Chakra.Modules.Logging.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Chakra.Modules.Logging;

/// <summary>
/// Logging module registration (<c>Order = 20</c>, <c>Schema = logging</c>).
/// Provides non-blocking bounded audit queueing, batch persistence, retention cleanup, and query endpoints.
/// </summary>
public sealed class LoggingModule : IWebChakraModule
{
    /// <summary>
    /// Optional connection string name for audit log persistence (falls back to <c>DefaultConnection</c> when omitted or identical).
    /// </summary>
    public const string ConnectionName = "LoggingConnection";

    /// <inheritdoc />
    public string Name => "Logging";

    /// <inheritdoc />
    public string Schema => "logging";

    /// <inheritdoc />
    public int Order => 20;

    /// <inheritdoc />
    public bool IsCore => true;

    /// <inheritdoc />
    public IEnumerable<Assembly> ApplicationAssemblies => [typeof(LoggingModule).Assembly];

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<LoggingDbContext>(configuration, Schema, Order, connectionName: ConnectionName);

        services.AddSingleton<ChannelAuditLogQueue>();
        services.AddSingleton<IAuditLogQueue>(sp => sp.GetRequiredService<ChannelAuditLogQueue>());

        services.AddSingleton<IPermissionDefinitionProvider, LoggingPermissionProvider>();
        services.AddSingleton<IMenuSeedProvider, LoggingMenuSeedProvider>();

        services.AddHostedService<AuditLogWriterHostedService>();
        services.AddHostedService<AuditLogCleanupHostedService>();
    }
}
