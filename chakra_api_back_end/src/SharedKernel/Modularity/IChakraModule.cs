using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Modularity;

/// <summary>
/// 模块自注册契约：每个业务或平台基础模块实现此接口，向宿主统一暴露服务、控制器与 CQRS 程序集
/// </summary>
public interface IChakraModule
{
    /// <summary>
    /// 模块唯一标识名称（如 Identity、Platform、Logging）
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 包含控制器（Controller）的程序集
    /// </summary>
    Assembly ControllerAssembly => GetType().Assembly;

    /// <summary>
    /// 包含 MediatR Handler 与 FluentValidation 验证器的程序集
    /// </summary>
    Assembly ApplicationAssembly => GetType().Assembly;

    /// <summary>
    /// 注册模块内部服务、DbContext、仓储及选项绑定
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="configuration">应用配置</param>
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}
