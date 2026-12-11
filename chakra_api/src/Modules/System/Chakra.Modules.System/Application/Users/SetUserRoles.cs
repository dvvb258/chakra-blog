using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Users;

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
    SystemDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    ICacheService cacheService)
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

        if (user.IsSuperAdmin && !IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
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
            user.IsSuperAdmin,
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
            await cacheService.RemoveAsync(SystemCacheKeys.UserPermissions(request.UserId), cancellationToken);
        }

        return Result.Success();
    }
}
