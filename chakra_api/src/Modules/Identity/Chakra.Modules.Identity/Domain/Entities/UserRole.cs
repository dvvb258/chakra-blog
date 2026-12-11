using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.Modules.Identity.Domain.Entities;

/// <summary>
/// Join entity linking a user to a role in <c>identity.user_roles</c>.
/// </summary>
public sealed class UserRole : Entity
{
    /// <summary>User identifier.</summary>
    public long UserId { get; private set; }

    /// <summary>Role identifier.</summary>
    public long RoleId { get; private set; }

    private UserRole()
    {
    }

    /// <summary>
    /// Creates a new user-role association.
    /// </summary>
    /// <param name="userId">User ID.</param>
    /// <param name="roleId">Role ID.</param>
    /// <returns>Initialized <see cref="UserRole"/>.</returns>
    public static UserRole Create(long userId, long roleId) => new()
    {
        Id = SnowflakeIdGenerator.NextId(),
        UserId = userId,
        RoleId = roleId,
    };
}
