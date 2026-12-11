using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Exceptions;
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
/// Handles <see cref="RefreshTokenCommand"/> with atomic refresh token rotation and token-family reuse detection.
/// Reusing an already-revoked token (or losing a concurrent rotation race) immediately invalidates the entire token family
/// and active access tokens.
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

        if (existing.IsRevoked)
        {
            return await HandleTokenReuseAsync(existing.FamilyId, existing.UserId, utcNow, cancellationToken);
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
            .AsNoTracking()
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
        var replacement = RefreshToken.Create(
            user.Id,
            existing.FamilyId,
            newPair.RefreshTokenHash,
            newPair.RefreshTokenExpiresAt,
            utcNow);

        if (dbContext.Database.IsRelational())
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var claimedCount = await dbContext.RefreshTokens
                .Where(rt => rt.Id == existing.Id && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(rt => rt.RevokedAt, utcNow)
                        .SetProperty(rt => rt.RevokeReason, "Rotated")
                        .SetProperty(rt => rt.ReplacedByTokenHash, newPair.RefreshTokenHash)
                        .SetProperty(rt => rt.Version, rt => rt.Version + 1),
                    cancellationToken);

            if (claimedCount != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                return await HandleTokenReuseAsync(existing.FamilyId, existing.UserId, utcNow, cancellationToken);
            }

            dbContext.RefreshTokens.Add(replacement);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            try
            {
                existing.Revoke(utcNow, "Rotated", newPair.RefreshTokenHash);
                dbContext.RefreshTokens.Add(replacement);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                dbContext.ChangeTracker.Clear();
                return await HandleTokenReuseAsync(existing.FamilyId, existing.UserId, utcNow, cancellationToken);
            }
        }

        return Result.Success(new LoginResponse(
            newPair.AccessToken,
            newPair.AccessTokenExpiresAt,
            newPair.RawRefreshToken,
            newPair.RefreshTokenExpiresAt,
            new UserSummaryDto(user.Id, user.Username, user.Nickname, user.Email, user.Avatar, user.IsActive)));
    }

    private async Task<Result<LoginResponse>> HandleTokenReuseAsync(
        long familyId,
        long userId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var familyTokens = await dbContext.RefreshTokens
            .Where(rt => rt.FamilyId == familyId && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var familyToken in familyTokens)
        {
            familyToken.Revoke(utcNow, "Refresh token reuse detected");
        }

        var compromisedUser = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (compromisedUser is not null)
        {
            compromisedUser.InvalidateTokens(utcNow);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await cacheInvalidator.InvalidateUserAccessAsync(userId, cancellationToken);

        return Result<LoginResponse>.Unauthorized(
            "IDENTITY.REFRESH_TOKEN_REUSED",
            "Refresh token reuse detected; session has been revoked.");
    }
}
