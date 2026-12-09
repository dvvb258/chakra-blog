namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Resolves effective permission codes for an authenticated user (backed by cache in the Identity module).
/// </summary>
public interface IPermissionChecker
{
    /// <summary>
    /// Returns the set of permission codes granted to the specified user.
    /// </summary>
    /// <param name="userId">Authenticated user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Read-only set of permission codes.</returns>
    Task<IReadOnlySet<string>> GetUserPermissionsAsync(
        long userId,
        CancellationToken cancellationToken = default);
}
