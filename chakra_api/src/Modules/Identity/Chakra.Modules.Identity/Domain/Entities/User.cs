using Chakra.BuildingBlocks.Core.Common;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.Modules.Identity.Contracts;

namespace Chakra.Modules.Identity.Domain.Entities;

/// <summary>
/// Core user aggregate stored in <c>identity.users</c>.
/// Contains only authentication and minimal profile fields; business attributes belong in module-owned profile tables.
/// </summary>
public sealed class User : AuditableEntity, IAggregateRoot
{
    /// <summary>Normalized unique login username.</summary>
    public string Username { get; private set; } = string.Empty;

    /// <summary>Salted PBKDF2 password hash.</summary>
    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>Display nickname.</summary>
    public string Nickname { get; private set; } = string.Empty;

    /// <summary>Optional normalized email address.</summary>
    public string? Email { get; private set; }

    /// <summary>Optional safe avatar URL or relative path.</summary>
    public string? Avatar { get; private set; }

    /// <summary>Whether the user account is active and permitted to authenticate.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Whether the user holds super-administrator privileges.</summary>
    public bool IsSuperAdmin { get; private set; }

    /// <summary>UTC threshold prior to which issued access tokens are rejected.</summary>
    public DateTimeOffset TokenValidAfter { get; private set; }

    private User()
    {
    }

    /// <summary>
    /// Creates a new user account and enqueues <see cref="UserCreatedIntegrationEvent"/>.
    /// </summary>
    /// <param name="username">Unique login username.</param>
    /// <param name="passwordHash">Pre-computed password hash.</param>
    /// <param name="nickname">Display nickname.</param>
    /// <param name="email">Optional email address.</param>
    /// <param name="avatar">Optional safe avatar URL or path.</param>
    /// <param name="isSuperAdmin">Super-admin flag.</param>
    /// <param name="utcNow">Current UTC timestamp.</param>
    /// <returns>Newly initialized <see cref="User"/>.</returns>
    public static User Create(
        string username,
        string passwordHash,
        string nickname,
        string? email,
        string? avatar,
        bool isSuperAdmin,
        DateTimeOffset utcNow)
    {
        var normalizedUsername = NormalizeUsername(username);
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("Password hash must not be empty.", "IDENTITY.INVALID_PASSWORD");
        }

        var normalizedNickname = string.IsNullOrWhiteSpace(nickname) ? normalizedUsername : nickname.Trim();
        var normalizedEmail = NormalizeEmail(email);
        var normalizedAvatar = NormalizeAvatar(avatar);

        var user = new User
        {
            Id = SnowflakeIdGenerator.NextId(),
            Username = normalizedUsername,
            PasswordHash = passwordHash,
            Nickname = normalizedNickname,
            Email = normalizedEmail,
            Avatar = normalizedAvatar,
            IsActive = true,
            IsSuperAdmin = isSuperAdmin,
            TokenValidAfter = TruncateToMilliseconds(utcNow),
        };

        user.AddIntegrationEvent(new UserCreatedIntegrationEvent(user.Id, user.Username, user.Nickname));
        return user;
    }

    /// <summary>
    /// Updates profile metadata fields.
    /// </summary>
    /// <param name="nickname">Display nickname.</param>
    /// <param name="email">Optional email address.</param>
    /// <param name="avatar">Optional safe avatar URL or path.</param>
    public void UpdateProfile(string nickname, string? email, string? avatar)
    {
        Nickname = string.IsNullOrWhiteSpace(nickname) ? Username : nickname.Trim();
        Email = NormalizeEmail(email);
        Avatar = NormalizeAvatar(avatar);
    }

    /// <summary>
    /// Replaces the password hash and invalidates previously issued access tokens.
    /// </summary>
    /// <param name="newPasswordHash">New password hash.</param>
    /// <param name="utcNow">Current UTC timestamp.</param>
    public void ChangePassword(string newPasswordHash, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
        {
            throw new DomainException("Password hash must not be empty.", "IDENTITY.INVALID_PASSWORD");
        }

        PasswordHash = newPasswordHash;
        TokenValidAfter = TruncateToMilliseconds(utcNow);
    }

    /// <summary>
    /// Upgrades the stored password hash in place (e.g., when PBKDF2 iteration count increases)
    /// without invalidating active sessions.
    /// </summary>
    /// <param name="rehashedPassword">Upgraded password hash.</param>
    public void UpgradePasswordHash(string rehashedPassword)
    {
        if (string.IsNullOrWhiteSpace(rehashedPassword))
        {
            throw new DomainException("Password hash must not be empty.", "IDENTITY.INVALID_PASSWORD");
        }

        PasswordHash = rehashedPassword;
    }

    /// <summary>
    /// Enables or disables the user account, revoking active tokens when disabled.
    /// </summary>
    /// <param name="isActive">Target active state.</param>
    /// <param name="utcNow">Current UTC timestamp.</param>
    public void SetActive(bool isActive, DateTimeOffset utcNow)
    {
        if (IsActive == isActive)
        {
            return;
        }

        IsActive = isActive;
        if (!isActive)
        {
            TokenValidAfter = TruncateToMilliseconds(utcNow);
            AddIntegrationEvent(new UserDisabledIntegrationEvent(Id, Username));
        }
    }

    /// <summary>
    /// Updates super-administrator privilege status.
    /// </summary>
    /// <param name="isSuperAdmin">Target super-admin state.</param>
    public void SetSuperAdmin(bool isSuperAdmin)
    {
        IsSuperAdmin = isSuperAdmin;
    }

    /// <summary>
    /// Revokes all previously issued access tokens by advancing <see cref="TokenValidAfter"/>.
    /// </summary>
    /// <param name="utcNow">Current UTC timestamp.</param>
    public void InvalidateTokens(DateTimeOffset utcNow)
    {
        TokenValidAfter = TruncateToMilliseconds(utcNow);
    }

    /// <summary>
    /// Soft-deletes the user, deactivates access, revokes tokens, and emits <see cref="UserDeletedIntegrationEvent"/>.
    /// </summary>
    /// <param name="utcNow">Current UTC timestamp.</param>
    public void DeleteAccount(DateTimeOffset utcNow)
    {
        if (IsDeleted)
        {
            return;
        }

        IsActive = false;
        TokenValidAfter = TruncateToMilliseconds(utcNow);
        SoftDelete();
        AddIntegrationEvent(new UserDeletedIntegrationEvent(Id, Username));
    }

    private static DateTimeOffset TruncateToMilliseconds(DateTimeOffset value)
        => DateTimeOffset.FromUnixTimeMilliseconds(value.ToUnixTimeMilliseconds());

    private static string NormalizeUsername(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new DomainException("Username must not be empty.", "IDENTITY.USERNAME_EMPTY");
        }

        return username.Trim().ToLowerInvariant();
    }

    private static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var trimmed = email.Trim().ToLowerInvariant();
        if (!UrlSafety.IsSafeEmail(trimmed))
        {
            throw new DomainException("Invalid email address format.", "IDENTITY.INVALID_EMAIL");
        }

        return trimmed;
    }

    private static string? NormalizeAvatar(string? avatar)
    {
        if (string.IsNullOrWhiteSpace(avatar))
        {
            return null;
        }

        var trimmed = avatar.Trim();
        if (!UrlSafety.IsSafeHttpOrRelativePath(trimmed))
        {
            throw new DomainException("Avatar must be a safe relative path or HTTP(S) URL.", "IDENTITY.INVALID_AVATAR");
        }

        return trimmed;
    }
}
