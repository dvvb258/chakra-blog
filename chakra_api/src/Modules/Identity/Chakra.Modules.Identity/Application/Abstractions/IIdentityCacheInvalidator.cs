namespace Chakra.Modules.Identity.Application.Abstractions;

/// <summary>
/// Active cache eviction coordinator for user access validation and RBAC permission sets.
/// </summary>
public interface IIdentityCacheInvalidator
{
    /// <summary>
    /// Evicts cached account status and <c>token_valid_after</c> metadata for a user.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InvalidateUserAccessAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Evicts cached effective permission codes for a user.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InvalidateUserPermissionsAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Evicts cached effective permission codes for all users assigned to the specified role.
    /// </summary>
    /// <param name="roleId">Role identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InvalidateUsersByRoleAsync(long roleId, CancellationToken cancellationToken = default);
}
