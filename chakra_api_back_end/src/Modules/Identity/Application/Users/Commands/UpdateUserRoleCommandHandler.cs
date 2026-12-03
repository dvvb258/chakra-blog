using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;
using SharedKernel.Constants;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 更新用户角色命令处理器
/// </summary>
public sealed class UpdateUserRoleCommandHandler : ICommandHandler<UpdateUserRoleCommand>
{
    private readonly IdentityDbContext _dbContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateUserRoleCommandHandler"/> class.
    /// </summary>
    /// <param name="dbContext">身份认证数据库上下文</param>
    public UpdateUserRoleCommandHandler(IdentityDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <inheritdoc />
    public async Task Handle(UpdateUserRoleCommand command, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == command.UserId, cancellationToken);

        if (user == null)
        {
            throw new NotFoundException("User", command.UserId);
        }

        // 1. 校验目标角色在系统角色表中是否存在且未软删除（大小写不敏感匹配，写入规范 Code）
        var targetRoleInput = command.Role.Trim();
        var roleEntity = await _dbContext.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Code.ToLower() == targetRoleInput.ToLower() && !r.IsDeleted, cancellationToken);

        if (roleEntity == null)
        {
            throw new BusinessException($"目标角色 [{targetRoleInput}] 不存在", 400);
        }

        // 2. 防死锁保护：默认超级管理员账号的系统管理员角色不可被降级
        if (user.Username == "admin" && !string.Equals(roleEntity.Code, RoleNames.Admin, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("默认超级管理员账号的系统管理员身份不可变更", 403);
        }

        user.UpdateRole(roleEntity.Code);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
