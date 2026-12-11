using System.ComponentModel.DataAnnotations;

namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Module-scoped JWT configuration bound from <c>JwtSettings</c>.
/// </summary>
public sealed class IdentityJwtOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "JwtSettings";

    /// <summary>Token issuer.</summary>
    [Required]
    public string Issuer { get; set; } = "ChakraCore";

    /// <summary>Token audience.</summary>
    [Required]
    public string Audience { get; set; } = "ChakraCore.Clients";

    /// <summary>Symmetric signing secret.</summary>
    [Required]
    [MinLength(32)]
    public string Secret { get; set; } = string.Empty;

    /// <summary>Access token lifetime in minutes.</summary>
    [Range(1, 1440)]
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Refresh token lifetime in days.</summary>
    [Range(1, 90)]
    public int RefreshTokenDays { get; set; } = 7;
}
