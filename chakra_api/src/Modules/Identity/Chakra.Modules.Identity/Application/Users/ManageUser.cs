using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Common;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Contracts;
using Chakra.Modules.Identity.Domain.Entities;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Application.Users;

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
    IdentityDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    IIdentityCacheInvalidator cacheInvalidator,
    IDistributedLock distributedLock,
    TimeProvider timeProvider)
    : ICommandHandler<UpdateUserCommand, Result<UserSummaryDto>>
{
    private const string SuperAdminMutationLockKey = "identity:super_admin:mutation";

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

            if (!IdentityAuthorityGuard.CanManageSuperAdmins(callerPerms))
            {
                return Result<UserSummaryDto>.Forbidden(
                    "IDENTITY.FORBIDDEN_SUPER_ADMIN",
                    "Only active super-administrators can modify super-admin accounts or flags.");
            }
        }

        await using var superAdminLock = user.IsSuperAdmin && (!request.IsSuperAdmin || !request.IsActive)
            ? await distributedLock.AcquireAsync(SuperAdminMutationLockKey, TimeSpan.FromSeconds(10), cancellationToken)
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
            await cacheInvalidator.InvalidateUserAccessAsync(user.Id, cancellationToken);
        }

        if (accessChanged || superAdminChanged)
        {
            await cacheInvalidator.InvalidateUserPermissionsAsync(user.Id, cancellationToken);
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

/// <summary>
/// Command replacing all role assignments for a user.
/// </summary>
public sealed record SetUserRolesCommand(long UserId, IReadOnlyList<long> RoleIds) : ICommand<Result>;

/// <summary>
/// Validator for <see cref="SetUserRolesCommand"/>.
/// </summary>
public sealed class SetUserRolesCommandValidator : AbstractValidator<SetUserRolesCommand>
{
    /// <summary>Initializes a new instance of the <see cref="SetUserRolesCommandValidator"/> class.</summary>
    public SetUserRolesCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0);
        RuleFor(x => x.RoleIds).NotNull();
        RuleForEach(x => x.RoleIds).GreaterThan(0);
    }
}

/// <summary>
/// Handles <see cref="SetUserRolesCommand"/>.
/// </summary>
public sealed class SetUserRolesHandler(
    IdentityDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    IIdentityCacheInvalidator cacheInvalidator)
    : ICommandHandler<SetUserRolesCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(SetUserRolesCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == request.UserId)
            .Select(u => new { u.Id, u.IsSuperAdmin })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return Result.NotFound("IDENTITY.USER_NOT_FOUND", $"User '{request.UserId}' was not found.");
        }

        var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(
            currentUser,
            permissionChecker,
            cancellationToken);

        if (user.IsSuperAdmin && !IdentityAuthorityGuard.CanManageSuperAdmins(callerPerms))
        {
            return Result.Forbidden(
                "IDENTITY.FORBIDDEN_SUPER_ADMIN",
                "Only active super-administrators can modify roles of a super-admin.");
        }

        var roleIds = request.RoleIds.Distinct().ToArray();
        var roleValidation = await IdentityAuthorityGuard.ValidateRoleAssignmentAsync(
            dbContext,
            callerPerms,
            roleIds,
            cancellationToken);
        if (roleValidation is not null)
        {
            return roleValidation;
        }

        var current = await dbContext.UserRoles
            .Where(ur => ur.UserId == request.UserId)
            .ToListAsync(cancellationToken);

        var targetSet = roleIds.ToHashSet();
        var existingSet = current.Select(ur => ur.RoleId).ToHashSet();

        var toRemove = current.Where(ur => !targetSet.Contains(ur.RoleId)).ToList();
        var toAdd = roleIds.Where(roleId => !existingSet.Contains(roleId)).ToList();

        if (toRemove.Count > 0)
        {
            dbContext.UserRoles.RemoveRange(toRemove);
        }

        foreach (var roleId in toAdd)
        {
            dbContext.UserRoles.Add(UserRole.Create(request.UserId, roleId));
        }

        if (toRemove.Count > 0 || toAdd.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await cacheInvalidator.InvalidateUserPermissionsAsync(request.UserId, cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>
/// Command soft-deleting a user account and immediately revoking all active tokens.
/// </summary>
public sealed record DeleteUserCommand(long UserId) : ICommand<Result>;

/// <summary>
/// Handles <see cref="DeleteUserCommand"/>.
/// </summary>
public sealed class DeleteUserHandler(
    IdentityDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    IIdentityCacheInvalidator cacheInvalidator,
    IDistributedLock distributedLock,
    TimeProvider timeProvider)
    : ICommandHandler<DeleteUserCommand, Result>
{
    private const string SuperAdminMutationLockKey = "identity:super_admin:mutation";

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

            if (!IdentityAuthorityGuard.CanManageSuperAdmins(callerPerms))
            {
                return Result.Forbidden(
                    "IDENTITY.FORBIDDEN_SUPER_ADMIN",
                    "Only active super-administrators can delete a super-admin account.");
            }
        }

        await using var superAdminLock = user.IsSuperAdmin && user.IsActive
            ? await distributedLock.AcquireAsync(SuperAdminMutationLockKey, TimeSpan.FromSeconds(10), cancellationToken)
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
        await cacheInvalidator.InvalidateUserAccessAsync(user.Id, cancellationToken);
        await cacheInvalidator.InvalidateUserPermissionsAsync(user.Id, cancellationToken);

        return Result.Success();
    }
}
