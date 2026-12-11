using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Common;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Domain.Constants;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Users;

/// <summary>
/// Command to update user profile, active state, or super-admin flag.
/// </summary>
public sealed record UpdateUserCommand(
    long UserId,
    string Nickname,
    string? Email,
    string? Avatar,
    bool IsActive,
    bool IsSuperAdmin) : ICommand<Result<UserSummaryDto>>;

/// <summary>
/// Validator for <see cref="UpdateUserCommand"/>.
/// </summary>
public sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    /// <summary>Initializes a new instance of the <see cref="UpdateUserCommandValidator"/> class.</summary>
    public UpdateUserCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0);
        RuleFor(x => x.Nickname).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Email)
            .Must(email => string.IsNullOrWhiteSpace(email) || UrlSafety.IsSafeEmail(email))
            .WithMessage("Invalid email address format.");
        RuleFor(x => x.Avatar)
            .Must(avatar => string.IsNullOrWhiteSpace(avatar) || UrlSafety.IsSafeHttpOrRelativePath(avatar))
            .WithMessage("Avatar must be a safe relative path or HTTP(S) URL.");
    }
}

/// <summary>
/// Handles <see cref="UpdateUserCommand"/> with super-admin guardrails, distributed lock protection for the last super-admin,
/// cache invalidation, and session revocation when disabled.
/// </summary>
public sealed class UpdateUserHandler(
    SystemDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    ICacheService cacheService,
    IDistributedLock distributedLock,
    TimeProvider timeProvider)
    : ICommandHandler<UpdateUserCommand, Result<UserSummaryDto>>
{
    /// <inheritdoc />
    public async Task<Result<UserSummaryDto>> Handle(UpdateUserCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

        if (user is null)
        {
            return Result<UserSummaryDto>.NotFound("IDENTITY.USER_NOT_FOUND", $"User '{request.UserId}' was not found.");
        }

        if (currentUser.UserId == user.Id && !request.IsActive)
        {
            return Result<UserSummaryDto>.Failure("IDENTITY.CANNOT_DISABLE_SELF", "You cannot disable your own active account.");
        }

        if (user.IsSuperAdmin || request.IsSuperAdmin)
        {
            var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(
                currentUser,
                permissionChecker,
                cancellationToken);

            if (!IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
            {
                return Result<UserSummaryDto>.Forbidden(
                    "IDENTITY.FORBIDDEN_SUPER_ADMIN",
                    "Only active super-administrators can modify super-admin accounts or flags.");
            }
        }

        await using var superAdminLock = user.IsSuperAdmin && (!request.IsSuperAdmin || !request.IsActive)
            ? await distributedLock.AcquireAsync(IdentityAuthorityGuard.SuperAdminMutationLockKey, TimeSpan.FromSeconds(10), cancellationToken)
            : null;

        if (user.IsSuperAdmin && (!request.IsSuperAdmin || !request.IsActive))
        {
            if (!await IdentityAuthorityGuard.HasAnotherActiveSuperAdminAsync(dbContext, user.Id, cancellationToken))
            {
                return Result<UserSummaryDto>.Failure(
                    "IDENTITY.LAST_SUPER_ADMIN",
                    "Cannot disable or demote the last active super-administrator.");
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            if (await dbContext.Users.AnyAsync(u => u.Email == normalizedEmail && u.Id != user.Id, cancellationToken))
            {
                return Result<UserSummaryDto>.Conflict(
                    "IDENTITY.EMAIL_EXISTS",
                    $"Email '{normalizedEmail}' is already in use.");
            }
        }

        var utcNow = timeProvider.GetUtcNow();
        var accessChanged = user.IsActive != request.IsActive;
        var superAdminChanged = user.IsSuperAdmin != request.IsSuperAdmin;

        user.UpdateProfile(request.Nickname, request.Email, request.Avatar);
        user.SetActive(request.IsActive, utcNow);
        user.SetSuperAdmin(request.IsSuperAdmin);

        if (superAdminChanged && !request.IsSuperAdmin)
        {
            var superRoleBindings = await (
                from ur in dbContext.UserRoles
                join r in dbContext.Roles on ur.RoleId equals r.Id
                where ur.UserId == user.Id && r.Code == IdentityRoleCodes.SuperAdmin
                select ur)
                .ToListAsync(cancellationToken);

            if (superRoleBindings.Count > 0)
            {
                dbContext.UserRoles.RemoveRange(superRoleBindings);
            }
        }

        if (accessChanged && !request.IsActive)
        {
            var activeTokens = await dbContext.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
            {
                token.Revoke(utcNow, "User disabled by administrator");
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (accessChanged)
        {
            await cacheService.RemoveAsync(SystemCacheKeys.UserAccess(user.Id), cancellationToken);
        }

        if (accessChanged || superAdminChanged)
        {
            await cacheService.RemoveAsync(SystemCacheKeys.UserPermissions(user.Id), cancellationToken);
        }

        return Result.Success(new UserSummaryDto(
            user.Id,
            user.Username,
            user.Nickname,
            user.Email,
            user.Avatar,
            user.IsActive));
    }
}
