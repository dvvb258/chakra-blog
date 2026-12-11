namespace Chakra.Modules.Identity.Contracts;

/// <summary>
/// Read-only cross-module service for resolving user identity summaries.
/// </summary>
public interface IUserLookupService
{
    /// <summary>
    /// Looks up a user summary by Snowflake ID, or returns <c>null</c> if not found.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>User summary DTO if found; otherwise <c>null</c>.</returns>
    Task<UserSummaryDto?> GetByIdAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up user summaries in batch by Snowflake IDs.
    /// </summary>
    /// <param name="userIds">Collection of user identifiers.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary keyed by user ID.</returns>
    Task<IReadOnlyDictionary<long, UserSummaryDto>> GetByIdsAsync(
        IEnumerable<long> userIds,
        CancellationToken cancellationToken = default);
}
