using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Domain.Entities;
using Platform.Infrastructure.Data;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Platform.Application.Settings.Commands;

/// <summary>
/// 更新系统设置命令处理器
/// </summary>
public sealed class UpdateSystemSettingsCommandHandler : ICommandHandler<UpdateSystemSettingsCommand>
{
    private readonly PlatformDbContext _dbContext;

    /// <summary>
    /// 初始化命令处理器
    /// </summary>
    /// <param name="dbContext">平台数据库上下文</param>
    public UpdateSystemSettingsCommandHandler(PlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <inheritdoc />
    public async Task Handle(UpdateSystemSettingsCommand command, CancellationToken cancellationToken)
    {
        var setting = await _dbContext.SystemSettings
            .FirstOrDefaultAsync(x => x.Id == SystemSetting.SingletonId, cancellationToken);

        if (setting == null)
        {
            _dbContext.SystemSettings.Add(new SystemSetting(command.ConfigJson));
        }
        else
        {
            setting.Update(command.ConfigJson);
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            throw new BusinessException(
                "系统设置表不存在：请检查数据库初始化脚本 scripts/sql/init.sql 是否已执行。",
                500);
        }
    }
}
