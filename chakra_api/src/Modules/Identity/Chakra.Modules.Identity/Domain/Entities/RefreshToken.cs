using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.Modules.Identity.Domain.Entities;

/// <summary>
/// Persisted rotating refresh token supporting token-family reuse detection in <c>identity.refresh_tokens</c>.
/// </summary>
public sealed class RefreshToken : Entity
{
    /// <summary>SHA-256 hash of the opaque refresh token.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Owning user identifier.</summary>
    public long UserId { get; private set; }

    /// <summary>Token family identifier shared across rotations of a single login session.</summary>
    public long FamilyId { get; private set; }

    /// <summary>UTC expiration timestamp.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>UTC revocation timestamp when rotated or invalidated.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>SHA-256 hash of the replacement refresh token when rotated.</summary>
    public string? ReplacedByTokenHash { get; private set; }

    /// <summary>Optional revocation reason.</summary>
    public string? RevokeReason { get; private set; }

    /// <summary>Optimistic concurrency version token.</summary>
    public int Version { get; private set; } = 1;

    private RefreshToken()
    {
    }

    /// <summary>
    /// Creates a new active refresh token record.
    /// </summary>
    /// <param name="userId">Owning user ID.</param>
    /// <param name="familyId">Session token family ID.</param>
    /// <param name="tokenHash">SHA-256 hash of the raw refresh token.</param>
    /// <param name="expiresAt">UTC expiration timestamp.</param>
    /// <param name="createdAt">UTC creation timestamp.</param>
    /// <returns>Initialized <see cref="RefreshToken"/>.</returns>
    public static RefreshToken Create(
        long userId,
        long familyId,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        return new RefreshToken
        {
            Id = SnowflakeIdGenerator.NextId(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = createdAt,
            Version = 1,
        };
    }

    /// <summary>
    /// Indicates whether the token has been revoked.
    /// </summary>
    public bool IsRevoked => RevokedAt.HasValue;

    /// <summary>
    /// Checks whether the token is active at the given UTC timestamp.
    /// </summary>
    /// <param name="utcNow">Current UTC timestamp.</param>
    /// <returns><c>true</c> if unrevoked and unexpired; otherwise <c>false</c>.</returns>
    public bool IsActive(DateTimeOffset utcNow) => !IsRevoked && ExpiresAt > utcNow;

    /// <summary>
    /// Revokes the refresh token with an explicit reason and optional replacement token hash.
    /// </summary>
    /// <param name="utcNow">UTC revocation timestamp.</param>
    /// <param name="reason">Revocation reason.</param>
    /// <param name="replacedByTokenHash">Replacement token hash when rotated.</param>
    public void Revoke(DateTimeOffset utcNow, string reason, string? replacedByTokenHash = null)
    {
        if (RevokedAt.HasValue)
        {
            return;
        }

        RevokedAt = utcNow;
        RevokeReason = reason;
        ReplacedByTokenHash = replacedByTokenHash;
        Version++;
    }
}
