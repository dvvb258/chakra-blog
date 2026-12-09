using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Modularity;

namespace Identity.Infrastructure;

/// <summary>
/// Identity 模块描述符
/// </summary>
public sealed class IdentityModule : IChakraModule
{
    /// <inheritdoc />
    public string Name => "Identity";

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityModule(configuration);
    }
}
