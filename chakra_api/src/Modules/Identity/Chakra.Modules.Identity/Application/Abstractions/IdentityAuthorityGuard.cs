using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.Modules.Identity.Domain.Constants;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Application.Abstractions;

/// <summary>
/// Shared privilege-escalation and super-admin protection checks across Identity user and role handlers.
/// </summary>
internal static class IdentityAuthorityGuard
{
    internal static async Task<IReadOnlySet<string>> GetCallerPermissionsAsync(
        ICurrentUser currentUser,
        IPermissionChecker permissionChecker,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        return await permissionChecker.GetUserPermissionsAsync(currentUser.UserId, cancellationToken);
    }

    internal static bool IsSuperAdminCaller(IReadOnlySet<string> callerPermissions)
        => callerPermissions.Contains(PermissionMetadata.SuperAdminWildcard);

    internal static bool CanManageSuperAdmins(IReadOnlySet<string> callerPermissions)
        => IsSuperAdminCaller(callerPermissions);

    internal static async Task<Result?> ValidateRoleAssignmentAsync(
        IdentityDbContext dbContext,
        IReadOnlySet<string> callerPermissions,
        IReadOnlyCollection<long> roleIds,
        CancellationToken cancellationToken)
    {
        if (roleIds.Count == 0)
        {
            return null;
        }

        var roles = await dbContext.Roles
            .AsNoTracking()
            .Where(r => roleIds.Contains(r.Id))
            .Select(r => new { r.Id, r.Code })
            .ToListAsync(cancellationToken);

        if (roles.Count != roleIds.Count)
        {
            return Result.NotFound("IDENTITY.ROLE_NOT_FOUND", "One or more specified roles do not exist.");
        }

        if (roles.Any(r => string.Equals(r.Code, IdentityRoleCodes.SuperAdmin, StringComparison.Ordinal))
            && !CanManageSuperAdmins(callerPermissions))
        {
            return Result.Forbidden(
                "IDENTITY.FORBIDDEN_SUPER_ADMIN_ROLE",
                "Only active super-administrators can assign the super_admin role.");
        }

        if (!IsSuperAdminCaller(callerPermissions))
        {
            var requiredPermissions = await dbContext.RolePermissions
                .AsNoTracking()
                .Where(rp => roleIds.Contains(rp.RoleId))
                .Select(rp => rp.PermissionCode)
                .Distinct()
                .ToListAsync(cancellationToken);

            var unowned = requiredPermissions.Where(p => !callerPermissions.Contains(p)).ToArray();
            if (unowned.Length > 0)
            {
                return Result.Forbidden(
                    "IDENTITY.PRIVILEGE_ESCALATION",
                    "You cannot assign roles that grant permissions you do not possess.");
            }
        }

        return null;
    }

    internal static async Task<bool> HasAnotherActiveSuperAdminAsync(
        IdentityDbContext dbContext,
        long excludedUserId,
        CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.IsSuperAdmin && u.IsActive && u.Id != excludedUserId, cancellationToken);
    }
}
