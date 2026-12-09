using Identity.Application.Common;
using Identity.Application.Common.Interfaces;
using Identity.Application.Users.DTOs;
using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 更新个人资料命令处理器
/// </summary>
public sealed class UpdateProfileCommandHandler : ICommandHandler<UpdateProfileCommand, CurrentUserDto>
{
    private readonly IdentityDbContext _dbContext;
    private readonly IIdentityReadStore _readStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateProfileCommandHandler"/> class.
    /// </summary>
    /// <param name="dbContext">身份认证数据库上下文</param>
    /// <param name="readStore">Identity 读模型存储</param>
    public UpdateProfileCommandHandler(
        IdentityDbContext dbContext,
        IIdentityReadStore readStore)
    {
        _dbContext = dbContext;
        _readStore = readStore;
    }

    public async Task<CurrentUserDto> Handle(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == command.UserId, cancellationToken);

        if (user == null)
        {
            throw new NotFoundException("User", command.UserId);
        }

        var req = command.Request;
        var normalizedEmail = req.Email?.Trim().ToLowerInvariant();

        // 邮箱变动时查重
        if (!string.IsNullOrWhiteSpace(normalizedEmail) && normalizedEmail != user.Email)
        {
            var emailExists = await _dbContext.Users
                .AnyAsync(u => u.Email == normalizedEmail && u.Id != command.UserId, cancellationToken);

            if (emailExists)
            {
                throw new BusinessException("该电子邮箱已被其他账号使用", 400);
            }
        }

        user.UpdateProfile(req.Nickname, normalizedEmail, req.AvatarUrl);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var (menus, permissions) = await _readStore.GetUserMenusAndPermissionsAsync(user.Role, cancellationToken);

        return CurrentUserDto.FromUser(user, menus, permissions);
    }
}
