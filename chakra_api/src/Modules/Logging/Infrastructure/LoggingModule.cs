using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Modularity;

namespace Logging.Infrastructure;

/// <summary>
/// Logging 模块描述符
/// </summary>
public sealed class LoggingModule : IChakraModule
{
    /// <inheritdoc />
    public string Name => "Logging";

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddLoggingModule(configuration);
    }
}
