namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Validates whether an authenticated user's JWT token remains active and unrevoked.
/// Implementations should back checks with short-TTL caching and active invalidation.
/// </summary>
public interface IUserAccessValidator
{
    /// <summary>
    /// Validates user account status and token issuance timestamp against <c>token_valid_after</c>.
    /// </summary>
    /// <param name="userId">Authenticated user ID.</param>
    /// <param name="tokenIssuedAt">UTC timestamp when the token was issued.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if the user is active and the token is still valid; otherwise <c>false</c>.</returns>
    Task<bool> ValidateAsync(
        long userId,
        DateTimeOffset tokenIssuedAt,
        CancellationToken cancellationToken = default);
}
