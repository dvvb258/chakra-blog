using Microsoft.AspNetCore.Authorization;

namespace Chakra.BuildingBlocks.Web.Authorization;

/// <summary>
/// Declarative permission authorization attribute supporting OR evaluation across multiple permission codes.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    /// <summary>
    /// Policy name prefix used by <see cref="PermissionPolicyProvider"/> to recognize dynamic permission policies.
    /// </summary>
    public const string PolicyPrefix = "PERM:";

    /// <summary>
    /// Permission codes required by the decorated endpoint (any match authorizes access).
    /// </summary>
    public string[] Permissions { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="RequirePermissionAttribute"/> class.
    /// </summary>
    /// <param name="permissions">One or more permission codes.</param>
    public RequirePermissionAttribute(params string[] permissions)
        : base(policy: PolicyPrefix + string.Join(",", permissions))
    {
        ArgumentNullException.ThrowIfNull(permissions);
        Permissions = permissions;
    }
}
