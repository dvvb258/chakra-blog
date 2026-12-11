using Chakra.Modules.Identity.Domain.Entities;

namespace Chakra.Modules.Identity.Application.Abstractions;

/// <summary>
/// Issued JWT access token and rotating refresh token pair.
/// </summary>
/// <param name="AccessToken">Signed JWT bearer access token.</param>
/// <param name="AccessTokenExpiresAt">UTC expiration timestamp of the access token.</param>
/// <param name="RawRefreshToken">Opaque raw refresh token returned to the client.</param>
/// <param name="RefreshTokenHash">SHA-256 hash stored in persistence.</param>
/// <param name="RefreshTokenExpiresAt">UTC expiration timestamp of the refresh token.</param>
public sealed record GeneratedTokenPair(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RawRefreshToken,
    string RefreshTokenHash,
    DateTimeOffset RefreshTokenExpiresAt);

/// <summary>
/// JWT access token and opaque refresh token generator.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Generates a new access token and refresh token pair for the specified user.
    /// </summary>
    /// <param name="user">Authenticated user aggregate.</param>
    /// <param name="roles">Role codes assigned to the user.</param>
    /// <returns>Generated token pair and hashes.</returns>
    GeneratedTokenPair GenerateTokenPair(User user, IEnumerable<string> roles);

    /// <summary>
    /// Computes the deterministic SHA-256 hash of a raw refresh token for lookup.
    /// </summary>
    /// <param name="rawRefreshToken">Raw refresh token string.</param>
    /// <returns>Hex-encoded SHA-256 hash.</returns>
    string HashRefreshToken(string rawRefreshToken);
}
