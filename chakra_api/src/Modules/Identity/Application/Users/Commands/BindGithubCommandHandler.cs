using Identity.Application.Common;
using Identity.Application.Common.Interfaces;
using Identity.Application.Users.DTOs;
using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 绑定 GitHub 账号命令处理器
/// </summary>
public sealed class BindGithubCommandHandler : ICommandHandler<BindGithubCommand, CurrentUserDto>
{
    private readonly IdentityDbContext _dbContext;
    private readonly IGitHubOAuthService _gitHubOAuthService;
    private readonly IIdentityReadStore _readStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="BindGithubCommandHandler"/> class.
    /// </summary>
    /// <param name="dbContext">身份认证数据库上下文</param>
    /// <param name="gitHubOAuthService">GitHub OAuth 服务</param>
    /// <param name="readStore">Identity 读模型存储</param>
    public BindGithubCommandHandler(
        IdentityDbContext dbContext,
        IGitHubOAuthService gitHubOAuthService,
        IIdentityReadStore readStore)
    {
        _dbContext = dbContext;
        _gitHubOAuthService = gitHubOAuthService;
        _readStore = readStore;
    }

    public async Task<CurrentUserDto> Handle(BindGithubCommand command, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == command.UserId, cancellationToken);

        if (user == null)
        {
            throw new NotFoundException("User", command.UserId);
        }

        if (string.Equals(user.Username, "admin", StringComparison.OrdinalIgnoreCase)
            || string.Equals(user.Role, SharedKernel.Constants.RoleNames.Admin, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("超级管理员账号禁止绑定第三方账号", 403);
        }

        // 通过授权码换取 GitHub 个人资料
        var githubUser = await _gitHubOAuthService.GetUserInfoByCodeAsync(command.Code, cancellationToken);

        // 检查该 GitHub ID 是否已被其他账号绑定
        var existingUser = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.GithubId == githubUser.Id && u.Id != command.UserId, cancellationToken);

        if (existingUser != null)
        {
            throw new BusinessException("该 GitHub 账号已绑定至其他系统用户", 400);
        }

        var safeAvatar = githubUser.AvatarUrl?.Length > 500 ? githubUser.AvatarUrl[..500] : githubUser.AvatarUrl;
        var rawNick = (githubUser.Name ?? githubUser.Login)?.Trim();
        var safeNick = rawNick?.Length > 50 ? rawNick[..50] : rawNick;

        user.BindGithub(githubUser.Id, safeAvatar, safeNick);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var (menus, permissions) = await _readStore.GetUserMenusAndPermissionsAsync(user.Role, cancellationToken);

        return CurrentUserDto.FromUser(user, menus, permissions);
    }
}
