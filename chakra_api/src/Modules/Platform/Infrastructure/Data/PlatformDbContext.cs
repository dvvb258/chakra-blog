using MediatR;
using Microsoft.EntityFrameworkCore;
using Platform.Domain.Entities;
using SharedKernel.Infrastructure;

namespace Platform.Infrastructure.Data;

/// <summary>
/// Platform 模块 EF Core 数据库上下文
/// </summary>
public class PlatformDbContext : ModuleDbContext
{
    /// <summary>
    /// 初始化平台数据库上下文
    /// </summary>
    /// <param name="options">数据库上下文选项</param>
    /// <param name="publisher">领域事件发布器</param>
    public PlatformDbContext(DbContextOptions<PlatformDbContext> options, IPublisher publisher)
        : base(options, publisher)
    {
    }

    /// <summary>
    /// 系统设置数据集（全系统单行配置）
    /// </summary>
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyEntityConventions();

        modelBuilder.Entity<SystemSetting>(builder =>
        {
            builder.ToTable("system_settings");
            builder.Property(x => x.ConfigJson)
                .HasColumnName("config")
                .HasColumnType("jsonb")
                .IsRequired();
        });
    }
}
