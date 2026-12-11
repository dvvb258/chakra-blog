using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Microsoft.AspNetCore.Authorization;

namespace Chakra.BuildingBlocks.Web.Authorization;

/// <summary>
/// Evaluates <see cref="PermissionRequirement"/> strictly via <see cref="IPermissionChecker"/> (fail-closed if unavailable).
/// Super-administrator status is resolved from the authoritative cached permission store rather than static JWT role claims.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly ICurrentUser _currentUser;
    private readonly IPermissionChecker? _permissionChecker;

    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="currentUser">Current authenticated user.</param>
    /// <param name="permissionChecker">Authoritative cached permission resolver.</param>
    public PermissionAuthorizationHandler(
        ICurrentUser currentUser,
        IPermissionChecker? permissionChecker = null)
    {
        _currentUser = currentUser;
        _permissionChecker = permissionChecker;
    }

    /// <inheritdoc />
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId <= 0 || requirement.Permissions.Count == 0)
        {
            return;
        }

        // Fail closed when no authoritative IPermissionChecker is registered.
        if (_permissionChecker is null)
        {
            return;
        }

        var granted = await _permissionChecker.GetUserPermissionsAsync(_currentUser.UserId);
        if (granted.Contains(PermissionMetadata.SuperAdminWildcard)
            || requirement.Permissions.Any(granted.Contains))
        {
            context.Succeed(requirement);
        }
    }
}
