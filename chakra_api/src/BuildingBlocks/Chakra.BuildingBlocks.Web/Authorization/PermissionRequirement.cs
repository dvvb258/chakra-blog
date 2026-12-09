using Microsoft.AspNetCore.Authorization;

namespace Chakra.BuildingBlocks.Web.Authorization;

/// <summary>
/// Authorization requirement specifying a set of permission codes (satisfied when any code matches).
/// </summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    /// <summary>
    /// Required permission codes evaluated with OR semantics.
    /// </summary>
    public IReadOnlyList<string> Permissions { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionRequirement"/> class.
    /// </summary>
    /// <param name="permissions">Required permission codes.</param>
    public PermissionRequirement(IReadOnlyList<string> permissions)
    {
        Permissions = permissions;
    }
}
