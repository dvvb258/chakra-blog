using Microsoft.AspNetCore.Authorization;

namespace SharedKernel.Application.Attributes;

/// <summary>
/// Declarative permission authorization attribute supporting OR evaluation across multiple codes.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    /// <summary>
    /// Permission codes required by the decorated endpoint (any match authorizes access).
    /// </summary>
    public string[] Permissions { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="RequirePermissionAttribute"/> class.
    /// </summary>
    /// <param name="permissions">One or more permission codes.</param>
    public RequirePermissionAttribute(params string[] permissions)
        : base(policy: string.Join(",", permissions))
    {
        Permissions = permissions;
    }
}
