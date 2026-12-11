using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.Modules.Identity.Domain.Entities;

/// <summary>
/// Permission grant binding a role to a permission code in <c>identity.role_permissions</c>.
/// </summary>
public sealed class RolePermission : Entity
{
    /// <summary>Role identifier.</summary>
    public long RoleId { get; private set; }

    /// <summary>Granted permission code.</summary>
    public string PermissionCode { get; private set; } = string.Empty;

    private RolePermission()
    {
    }

    /// <summary>
    /// Creates a new role-permission grant.
    /// </summary>
    /// <param name="roleId">Role ID.</param>
    /// <param name="permissionCode">Permission code.</param>
    /// <returns>Initialized <see cref="RolePermission"/>.</returns>
    public static RolePermission Create(long roleId, string permissionCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);

        return new RolePermission
        {
            Id = SnowflakeIdGenerator.NextId(),
            RoleId = roleId,
            PermissionCode = permissionCode.Trim(),
        };
    }
}
