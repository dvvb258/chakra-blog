using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Roles;

/// <summary>Command to soft-delete a custom role.</summary>
public sealed record DeleteRoleCommand(long RoleId) : ICommand<Result>;

/// <summary>Handles <see cref="DeleteRoleCommand"/>.</summary>
public sealed class DeleteRoleHandler(
    SystemDbContext dbContext,
    ICacheService cacheService) : ICommandHandler<DeleteRoleCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteRoleCommand request, CancellationToken cancellationToken)
    {
        var role = await dbContext.Roles.FirstOrDefaultAsync(r => r.Id == request.RoleId, cancellationToken);
        if (role is null)
        {
            return Result.NotFound("IDENTITY.ROLE_NOT_FOUND", $"Role '{request.RoleId}' was not found.");
        }

        if (role.IsSystem)
        {
            return Result.Failure("IDENTITY.SYSTEM_ROLE_LOCKED", "Built-in system roles cannot be deleted.");
        }

        var affectedUserIds = await dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.RoleId == role.Id)
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var userRoles = await dbContext.UserRoles.Where(ur => ur.RoleId == role.Id).ToListAsync(cancellationToken);
        var roleMenus = await dbContext.RoleMenus.Where(rm => rm.RoleId == role.Id).ToListAsync(cancellationToken);
        var rolePerms = await dbContext.RolePermissions.Where(rp => rp.RoleId == role.Id).ToListAsync(cancellationToken);

        dbContext.UserRoles.RemoveRange(userRoles);
        dbContext.RoleMenus.RemoveRange(roleMenus);
        dbContext.RolePermissions.RemoveRange(rolePerms);
        role.SoftDelete();

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var userId in affectedUserIds)
        {
            await cacheService.RemoveAsync(SystemCacheKeys.UserPermissions(userId), cancellationToken);
        }

        return Result.Success();
    }
}
