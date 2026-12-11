using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Auth;

/// <summary>
/// Authenticated session payload returned by login and token refresh operations.
/// </summary>
/// <param name="AccessToken">JWT bearer access token.</param>
/// <param name="AccessTokenExpiresAt">UTC expiration timestamp of the access token.</param>
/// <param name="RefreshToken">Opaque rotating refresh token.</param>
/// <param name="RefreshTokenExpiresAt">UTC expiration timestamp of the refresh token.</param>
/// <param name="User">Authenticated user summary.</param>
public sealed record LoginResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserSummaryDto User);

/// <summary>
/// Command to authenticate a user with username and password.
/// </summary>
/// <param name="Username">Login username.</param>
/// <param name="Password">Plaintext password.</param>
public sealed record LoginCommand(string Username, string Password) : ICommand<Result<LoginResponse>>;

/// <summary>
/// Validator for <see cref="LoginCommand"/>.
/// </summary>
public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    /// <summary>Initializes a new instance of the <see cref="LoginCommandValidator"/> class.</summary>
    public LoginCommandValidator()
    {
        RuleFor(x => x.Username).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

/// <summary>
/// Handles <see cref="LoginCommand"/> with password verification, account status checks,
/// JWT issuance, and refresh token family creation.
/// </summary>
public sealed class LoginHandler(
    SystemDbContext dbContext,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    TimeProvider timeProvider)
    : ICommandHandler<LoginCommand, Result<LoginResponse>>
{
    // Constant PBKDF2 dummy hash used when username does not exist to prevent timing enumeration.
    private const string DummyPasswordHash = "pbkdf2-sha256$210000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    /// <inheritdoc />
    public async Task<Result<LoginResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedUsername = request.Username.Trim().ToLowerInvariant();
        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Username == normalizedUsername, cancellationToken);

        if (user is null)
        {
            _ = passwordHasher.VerifyPassword(request.Password, DummyPasswordHash);
            return Result<LoginResponse>.Unauthorized(
                "IDENTITY.INVALID_CREDENTIALS",
                "Invalid username or password.");
        }

        if (!passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            return Result<LoginResponse>.Unauthorized(
                "IDENTITY.INVALID_CREDENTIALS",
                "Invalid username or password.");
        }

        if (!user.IsActive)
        {
            return Result<LoginResponse>.Forbidden(
                "IDENTITY.USER_DISABLED",
                "This user account has been disabled.");
        }

        if (passwordHasher.NeedsRehash(user.PasswordHash))
        {
            user.UpgradePasswordHash(passwordHasher.HashPassword(request.Password));
        }

        var utcNow = timeProvider.GetUtcNow();
        var tokenPair = tokenService.GenerateTokenPair(user);
        var familyId = Chakra.BuildingBlocks.Core.Domain.SnowflakeIdGenerator.NextId();

        dbContext.RefreshTokens.Add(RefreshToken.Create(
            user.Id,
            familyId,
            tokenPair.RefreshTokenHash,
            tokenPair.RefreshTokenExpiresAt,
            utcNow));

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new LoginResponse(
            tokenPair.AccessToken,
            tokenPair.AccessTokenExpiresAt,
            tokenPair.RawRefreshToken,
            tokenPair.RefreshTokenExpiresAt,
            new UserSummaryDto(user.Id, user.Username, user.Nickname, user.Email, user.Avatar, user.IsActive)));
    }
}
