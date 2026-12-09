using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Application;

/// <summary>
/// Platform Application 层依赖注入扩展
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// 注册 Platform Application 层服务（FluentValidation 验证器）
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddPlatformApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        return services;
    }
}
