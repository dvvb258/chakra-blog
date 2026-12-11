using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Contracts;
using Chakra.Modules.Identity.Domain.Entities;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Application.Auth;

/// <summary>
/// Command to rotate an existing refresh token and issue a fresh token pair.
/// </summary>
/// <param name="RefreshToken">Raw opaque refresh token.</param>
public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<Result<LoginResponse>>;

/// <summary>
/// Validator for <see cref="RefreshTokenCommand"/>.
/// </summary>
public sealed class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
{
    /// <summary>Initializes a new instance of the <see cref="RefreshTokenCommandValidator"/> class.</summary>
    public RefreshTokenCommandValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
    }
}

/// <summary>
/// Handles <see cref="RefreshTokenCommand"/> with refresh token rotation and token-family reuse detection.
/// Reusing an already-revoked token immediately invalidates the entire token family and active access tokens.
/// </summary>
public sealed class RefreshTokenHandler(
    IdentityDbContext dbContext,
    ITokenService tokenService,
    IIdentityCacheInvalidator cacheInvalidator,
    TimeProvider timeProvider)
    : ICommandHandler<RefreshTokenCommand, Result<LoginResponse>>
{
    /// <inheritdoc />
    public async Task<Result<LoginResponse>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var tokenHash = tokenService.HashRefreshToken(request.RefreshToken);
        var existing = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        if (existing is null)
        {
            return Result<LoginResponse>.Unauthorized(
                "IDENTITY.INVALID_REFRESH_TOKEN",
                "Refresh token is invalid.");
        }

        var utcNow = timeProvider.GetUtcNow();

        // Reuse detection: if a previously rotated or revoked token is presented again, revoke the entire family.
        if (existing.IsRevoked)
        {
            var familyTokens = await dbContext.RefreshTokens
                .Where(rt => rt.FamilyId == existing.FamilyId && rt.RevokedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var familyToken in familyTokens)
            {
                familyToken.Revoke(utcNow, "Refresh token reuse detected");
            }

            var compromisedUser = await dbContext.Users
                .FirstOrDefaultAsync(u => u.Id == existing.UserId, cancellationToken);
            if (compromisedUser is not null)
            {
                compromisedUser.InvalidateTokens(utcNow);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await cacheInvalidator.InvalidateUserAccessAsync(existing.UserId, cancellationToken);

            return Result<LoginResponse>.Unauthorized(
                "IDENTITY.REFRESH_TOKEN_REUSED",
                "Refresh token reuse detected; session has been revoked.");
        }

        if (existing.ExpiresAt <= utcNow)
        {
            existing.Revoke(utcNow, "Expired");
            await dbContext.SaveChangesAsync(cancellationToken);

            return Result<LoginResponse>.Unauthorized(
                "IDENTITY.REFRESH_TOKEN_EXPIRED",
                "Refresh token has expired.");
        }

        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == existing.UserId, cancellationToken);

        if (user is null)
        {
            return Result<LoginResponse>.Unauthorized(
                "IDENTITY.INVALID_REFRESH_TOKEN",
                "Associated user account no longer exists.");
        }

        if (!user.IsActive)
        {
            return Result<LoginResponse>.Forbidden(
                "IDENTITY.USER_DISABLED",
                "This user account has been disabled.");
        }

        var roleCodes = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == user.Id
            select r.Code)
            .ToListAsync(cancellationToken);

        var newPair = tokenService.GenerateTokenPair(user, roleCodes);
        existing.Revoke(utcNow, "Rotated", newPair.RefreshTokenHash);

        dbContext.RefreshTokens.Add(RefreshToken.Create(
            user.Id,
            existing.FamilyId,
            newPair.RefreshTokenHash,
            newPair.RefreshTokenExpiresAt,
            utcNow));

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new LoginResponse(
            newPair.AccessToken,
            newPair.AccessTokenExpiresAt,
            newPair.RawRefreshToken,
            newPair.RefreshTokenExpiresAt,
            new UserSummaryDto(user.Id, user.Username, user.Nickname, user.Email, user.Avatar, user.IsActive)));
    }
}
