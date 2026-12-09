using System.ComponentModel.DataAnnotations;

namespace Chakra.ApiHost.Configuration;

/// <summary>
/// Strongly typed JWT authentication and token lifetime settings.
/// </summary>
public sealed class JwtSettings
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "JwtSettings";

    /// <summary>
    /// Token issuer identifier.
    /// </summary>
    [Required]
    public string Issuer { get; set; } = "ChakraCore";

    /// <summary>
    /// Token audience identifier.
    /// </summary>
    [Required]
    public string Audience { get; set; } = "ChakraCore.Clients";

    /// <summary>
    /// Symmetric HMAC-SHA256 signing key (minimum 32 characters, no placeholders).
    /// </summary>
    [Required]
    [MinLength(32, ErrorMessage = "JwtSettings:Secret must be at least 32 characters long.")]
    public string Secret { get; set; } = string.Empty;

    /// <summary>
    /// Access token lifetime in minutes.
    /// </summary>
    [Range(1, 1440)]
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>
    /// Refresh token lifetime in days.
    /// </summary>
    [Range(1, 90)]
    public int RefreshTokenDays { get; set; } = 7;
}
