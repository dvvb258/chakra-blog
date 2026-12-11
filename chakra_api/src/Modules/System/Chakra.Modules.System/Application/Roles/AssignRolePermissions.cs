using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Roles;

/// <summary>Command replacing permission codes granted to a role.</summary>
public sealed record AssignRolePermissionsCommand(long RoleId, IReadOnlyList<string> PermissionCodes) : ICommand<Result>;

/// <summary>Validator for <see cref="AssignRolePermissionsCommand"/>.</summary>
public sealed class AssignRolePermissionsCommandValidator : AbstractValidator<AssignRolePermissionsCommand>
{
    /// <summary>Initializes a new instance of the <see cref="AssignRolePermissionsCommandValidator"/> class.</summary>
    public AssignRolePermissionsCommandValidator()
    {
        RuleFor(x => x.RoleId).GreaterThan(0);
        RuleFor(x => x.PermissionCodes).NotNull();
        RuleForEach(x => x.PermissionCodes).NotEmpty().MaximumLength(128);
    }
}

/// <summary>Handles <see cref="AssignRolePermissionsCommand"/> and evicts affected user permission caches.</summary>
public sealed class AssignRolePermissionsHandler(
    SystemDbContext dbContext,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    ICacheService cacheService) : ICommandHandler<AssignRolePermissionsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(AssignRolePermissionsCommand request, CancellationToken cancellationToken)
    {
        var role = await dbContext.Roles
            .AsNoTracking()
            .Where(r => r.Id == request.RoleId)
            .Select(r => new { r.Id, r.Code, r.IsSystem })
            .FirstOrDefaultAsync(cancellationToken);
        if (role is null)
        {
            return Result.NotFound("IDENTITY.ROLE_NOT_FOUND", $"Role '{request.RoleId}' was not found.");
        }

        var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(
            currentUser,
            permissionChecker,
            cancellationToken);

        var roleGuardError = IdentityAuthorityGuard.ValidateSystemRoleModification(role.Code, role.IsSystem, callerPerms);
        if (roleGuardError is not null)
        {
            return roleGuardError;
        }

        var validCodes = IdentityAuthorityGuard.CollectPermissionCodes(permissionProviders);
        var requestedCodes = request.PermissionCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var invalidCodes = requestedCodes.Where(c => !validCodes.Contains(c)).ToArray();
        if (invalidCodes.Length > 0)
        {
            return Result.Validation(
                "IDENTITY.UNKNOWN_PERMISSION_CODE",
                $"Unknown permission codes: {string.Join(", ", invalidCodes)}.");
        }

        var current = await dbContext.RolePermissions
            .Where(rp => rp.RoleId == request.RoleId)
            .ToListAsync(cancellationToken);

        if (!IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
        {
            var unownedRequested = requestedCodes.Where(c => !callerPerms.Contains(c)).ToArray();
            var unownedExisting = current.Select(rp => rp.PermissionCode).Where(c => !callerPerms.Contains(c)).ToArray();
            if (unownedRequested.Length > 0 || unownedExisting.Length > 0)
            {
                return Result.Forbidden(
                    "IDENTITY.PRIVILEGE_ESCALATION",
                    "You cannot grant or revoke permissions that you do not possess.");
            }
        }

        var targetSet = requestedCodes.ToHashSet(StringComparer.Ordinal);
        var existingSet = current.Select(rp => rp.PermissionCode).ToHashSet(StringComparer.Ordinal);

        var toRemove = current.Where(rp => !targetSet.Contains(rp.PermissionCode)).ToList();
        var toAdd = requestedCodes.Where(code => !existingSet.Contains(code)).ToList();

        if (toRemove.Count > 0)
        {
            dbContext.RolePermissions.RemoveRange(toRemove);
        }

        foreach (var code in toAdd)
        {
            dbContext.RolePermissions.Add(RolePermission.Create(request.RoleId, code));
        }

        if (toRemove.Count > 0 || toAdd.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);

            var affectedUserIds = await dbContext.UserRoles
                .AsNoTracking()
                .Where(ur => ur.RoleId == request.RoleId)
                .Select(ur => ur.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);

            foreach (var batch in affectedUserIds.Chunk(50))
            {
                await Task.WhenAll(batch.Select(userId =>
                    cacheService.RemoveAsync(SystemCacheKeys.UserPermissions(userId), cancellationToken)));
            }
        }

        return Result.Success();
    }
}
