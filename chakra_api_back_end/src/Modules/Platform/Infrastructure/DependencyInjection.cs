using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Application;
using Platform.Application.Common;
using Platform.Infrastructure.Data;
using Platform.Infrastructure.Services;
using SharedKernel.Modularity;

namespace Platform.Infrastructure;

/// <summary>
/// Platform 模块依赖注入扩展
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// 添加 Platform 模块全部服务（系统设置 + 媒体存储 + 权限定义）
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="configuration">应用配置</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddPlatformModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformApplication();
        services.AddSingleton<IPermissionDefinitionProvider, PlatformPermissionDefinitionProvider>();

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("未配置 ConnectionStrings:DefaultConnection 数据库连接字符串。");
        }

        services.AddDbContext<PlatformDbContext>(options =>
        {
            options.UseNpgsql(connectionString)
                   .UseSnakeCaseNamingConvention();
        });

        services.AddSingleton<IPlatformDbConnectionFactory>(new NpgsqlConnectionFactory(connectionString));

        services.Configure<StorageSettings>(configuration.GetSection(StorageSettings.SectionName));
        services.Configure<LocalStorageSettings>(configuration.GetSection(LocalStorageSettings.SectionName));
        services.Configure<S3StorageSettings>(options =>
        {
            var s3Section = configuration.GetSection("Storage:S3").Exists()
                ? configuration.GetSection("Storage:S3")
                : configuration.GetSection(S3StorageSettings.SectionName);
            s3Section.Bind(options);
        });

        var storageProvider = configuration["Storage:Provider"] ?? "Local";
        if (storageProvider.Equals("S3", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IStorageService, S3StorageService>();
        }
        else
        {
            services.AddScoped<IStorageService, LocalStorageService>();
        }

        return services;
    }
}
