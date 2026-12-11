using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.Modules.Identity.Domain.Entities;

/// <summary>
/// Join entity linking a role to a navigation menu node in <c>identity.role_menus</c>.
/// </summary>
public sealed class RoleMenu : Entity
{
    /// <summary>Role identifier.</summary>
    public long RoleId { get; private set; }

    /// <summary>Menu identifier.</summary>
    public long MenuId { get; private set; }

    private RoleMenu()
    {
    }

    /// <summary>
    /// Creates a new role-menu binding.
    /// </summary>
    /// <param name="roleId">Role ID.</param>
    /// <param name="menuId">Menu ID.</param>
    /// <returns>Initialized <see cref="RoleMenu"/>.</returns>
    public static RoleMenu Create(long roleId, long menuId) => new()
    {
        Id = SnowflakeIdGenerator.NextId(),
        RoleId = roleId,
        MenuId = menuId,
    };
}
