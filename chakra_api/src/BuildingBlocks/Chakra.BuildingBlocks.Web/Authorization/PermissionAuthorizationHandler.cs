using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.AspNetCore.Authorization;

namespace Chakra.BuildingBlocks.Web.Authorization;

/// <summary>
/// Evaluates <see cref="PermissionRequirement"/> with super-admin bypass, cached permission store lookup,
/// and JWT <c>permission</c> claim fallback.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly ICurrentUser _currentUser;
    private readonly IPermissionChecker? _permissionChecker;

    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="currentUser">Current authenticated user.</param>
    /// <param name="permissionChecker">Optional cached permission resolver.</param>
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
        if (!_currentUser.IsAuthenticated)
        {
            return;
        }

        // Super administrators bypass granular permission checks.
        if (_currentUser.IsInRole("super_admin") || _currentUser.IsInRole("SuperAdmin"))
        {
            context.Succeed(requirement);
            return;
        }

        if (requirement.Permissions.Count == 0)
        {
            context.Succeed(requirement);
            return;
        }

        if (_permissionChecker is not null && _currentUser.UserId > 0)
        {
            var granted = await _permissionChecker.GetUserPermissionsAsync(_currentUser.UserId);
            if (requirement.Permissions.Any(granted.Contains))
            {
                context.Succeed(requirement);
            }

            return;
        }

        var claimPermissions = context.User.FindAll("permission").Select(c => c.Value);
        if (requirement.Permissions.Any(p => claimPermissions.Contains(p, StringComparer.Ordinal)))
        {
            context.Succeed(requirement);
        }
    }
}
