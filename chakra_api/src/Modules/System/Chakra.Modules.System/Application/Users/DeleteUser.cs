using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Users;

/// <summary>
/// Command soft-deleting a user account and immediately revoking all active tokens.
/// </summary>
public sealed record DeleteUserCommand(long UserId) : ICommand<Result>;

/// <summary>
/// Handles <see cref="DeleteUserCommand"/>.
/// </summary>
public sealed class DeleteUserHandler(
    SystemDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    ICacheService cacheService,
    IDistributedLock distributedLock,
    TimeProvider timeProvider)
    : ICommandHandler<DeleteUserCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteUserCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId == request.UserId)
        {
            return Result.Failure("IDENTITY.CANNOT_DELETE_SELF", "You cannot delete your own active account.");
        }

        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

        if (user is null)
        {
            return Result.NotFound("IDENTITY.USER_NOT_FOUND", $"User '{request.UserId}' was not found.");
        }

        if (user.IsSuperAdmin)
        {
            var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(
                currentUser,
                permissionChecker,
                cancellationToken);

            if (!IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
            {
                return Result.Forbidden(
                    "IDENTITY.FORBIDDEN_SUPER_ADMIN",
                    "Only active super-administrators can delete a super-admin account.");
            }
        }

        await using var superAdminLock = user.IsSuperAdmin && user.IsActive
            ? await distributedLock.AcquireAsync(IdentityAuthorityGuard.SuperAdminMutationLockKey, TimeSpan.FromSeconds(10), cancellationToken)
            : null;

        if (user.IsSuperAdmin
            && user.IsActive
            && !await IdentityAuthorityGuard.HasAnotherActiveSuperAdminAsync(dbContext, user.Id, cancellationToken))
        {
            return Result.Failure(
                "IDENTITY.LAST_SUPER_ADMIN",
                "Cannot delete the last active super-administrator.");
        }

        var utcNow = timeProvider.GetUtcNow();
        user.DeleteAccount(utcNow);

        var activeTokens = await dbContext.RefreshTokens
            .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in activeTokens)
        {
            token.Revoke(utcNow, "User account deleted");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await cacheService.RemoveAsync(SystemCacheKeys.UserAccess(user.Id), cancellationToken);
        await cacheService.RemoveAsync(SystemCacheKeys.UserPermissions(user.Id), cancellationToken);

        return Result.Success();
    }
}
