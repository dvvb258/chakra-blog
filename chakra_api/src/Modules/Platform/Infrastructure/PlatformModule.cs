using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Modularity;

namespace Platform.Infrastructure;

/// <summary>
/// Platform module registration descriptor.
/// </summary>
public sealed class PlatformModule : IChakraModule
{
    /// <inheritdoc />
    public string Name => "Platform";

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformModule(configuration);
    }
}
