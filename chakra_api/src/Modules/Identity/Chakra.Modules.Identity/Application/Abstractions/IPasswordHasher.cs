namespace Chakra.Modules.Identity.Application.Abstractions;

/// <summary>
/// Password hashing and verification service for user credentials.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>
    /// Computes a salted cryptographic hash for the specified plaintext password.
    /// </summary>
    /// <param name="password">Plaintext password.</param>
    /// <returns>Encoded password hash string.</returns>
    string HashPassword(string password);

    /// <summary>
    /// Verifies a plaintext password against a stored password hash in constant time.
    /// </summary>
    /// <param name="password">Plaintext password candidate.</param>
    /// <param name="passwordHash">Stored password hash.</param>
    /// <returns><c>true</c> if matched; otherwise <c>false</c>.</returns>
    bool VerifyPassword(string password, string passwordHash);

    /// <summary>
    /// Determines whether an existing password hash uses outdated parameters and should be re-hashed on login.
    /// </summary>
    /// <param name="passwordHash">Stored password hash.</param>
    /// <returns><c>true</c> if rehashing is recommended; otherwise <c>false</c>.</returns>
    bool NeedsRehash(string passwordHash) => false;
}
