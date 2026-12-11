using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Chakra.BuildingBlocks.Core.Options;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// HS256 JWT access token and cryptographically random refresh token generator.
/// Includes millisecond-precision <c>iat_ms</c> alongside standard <c>iat</c> for sub-second revocation checks.
/// </summary>
public sealed class JwtTokenService : ITokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly SigningCredentials _signingCredentials;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtTokenService"/> class.
    /// </summary>
    /// <param name="options">JWT configuration options.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Secret));
        _signingCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    /// <inheritdoc />
    public GeneratedTokenPair GenerateTokenPair(User user, IEnumerable<string> roles)
    {
        ArgumentNullException.ThrowIfNull(user);

        var utcNow = _timeProvider.GetUtcNow();
        var accessExpires = utcNow.AddMinutes(_options.AccessTokenMinutes);
        var refreshExpires = utcNow.AddDays(_options.RefreshTokenDays);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Iat, utcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new("iat_ms", utcNow.ToUnixTimeMilliseconds().ToString(), ClaimValueTypes.Integer64),
        };

        foreach (var role in roles.Distinct(StringComparer.Ordinal))
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = utcNow.UtcDateTime,
            Expires = accessExpires.UtcDateTime,
            SigningCredentials = _signingCredentials,
        };

        var handler = new JwtSecurityTokenHandler();
        var token = handler.CreateToken(descriptor);
        var accessToken = handler.WriteToken(token);

        var rawRefreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var refreshTokenHash = HashRefreshToken(rawRefreshToken);

        return new GeneratedTokenPair(
            accessToken,
            accessExpires,
            rawRefreshToken,
            refreshTokenHash,
            refreshExpires);
    }

    /// <inheritdoc />
    public string HashRefreshToken(string rawRefreshToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawRefreshToken);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken.Trim()));
        return Convert.ToHexStringLower(bytes);
    }
}
