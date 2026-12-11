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
    /// <param name="permissions">One or more non-empty permission codes.</param>
    /// <exception cref="ArgumentException">Thrown when no valid permission codes are supplied.</exception>
    public RequirePermissionAttribute(params string[] permissions)
        : base(policy: PolicyPrefix + string.Join(",", ValidatePermissions(permissions)))
    {
        Permissions = permissions;
    }

    private static string[] ValidatePermissions(string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        if (permissions.Length == 0 || permissions.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException(
                "At least one non-empty permission code must be specified. Use [Authorize] for authentication-only endpoints.",
                nameof(permissions));
        }

        return permissions;
    }
}
