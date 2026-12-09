using Identity.Application.Common;
using Identity.Application.Common.Interfaces;
using Identity.Application.Users.DTOs;
using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 解绑 GitHub 账号命令处理器
/// </summary>
public sealed class UnbindGithubCommandHandler : ICommandHandler<UnbindGithubCommand, CurrentUserDto>
{
    private readonly IdentityDbContext _dbContext;
    private readonly IIdentityReadStore _readStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnbindGithubCommandHandler"/> class.
    /// </summary>
    /// <param name="dbContext">身份认证数据库上下文</param>
    /// <param name="readStore">Identity 读模型存储</param>
    public UnbindGithubCommandHandler(
        IdentityDbContext dbContext,
        IIdentityReadStore readStore)
    {
        _dbContext = dbContext;
        _readStore = readStore;
    }

    public async Task<CurrentUserDto> Handle(UnbindGithubCommand command, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == command.UserId, cancellationToken);

        if (user == null)
        {
            throw new NotFoundException("User", command.UserId);
        }

        if (!user.HasPassword)
        {
            throw new BusinessException("当前账号尚未设置本地登录密码，解绑 GitHub 后将无法登录系统，请先设置登录密码！", 400);
        }

        user.UnbindGithub();
        await _dbContext.SaveChangesAsync(cancellationToken);

        var (menus, permissions) = await _readStore.GetUserMenusAndPermissionsAsync(user.Role, cancellationToken);

        return CurrentUserDto.FromUser(user, menus, permissions);
    }
}
