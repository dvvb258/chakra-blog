using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Auth;

/// <summary>
/// Command to log out the current user.
/// When <paramref name="RefreshToken"/> is provided, revokes only that session's refresh token family without disrupting other devices.
/// When omitted, revokes all active refresh tokens and invalidates all active access tokens across all devices.
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
/// <param name="RefreshToken">Optional specific refresh token to revoke; if omitted, all user sessions are revoked.</param>
public sealed record LogoutCommand(long UserId, string? RefreshToken = null) : ICommand<Result>;

/// <summary>
/// Handles <see cref="LogoutCommand"/>.
/// </summary>
public sealed class LogoutHandler(
    SystemDbContext dbContext,
    ITokenService tokenService,
    ICacheService cacheService,
    TimeProvider timeProvider)
    : ICommandHandler<LogoutCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

        if (user is null)
        {
            return Result.NotFound("IDENTITY.USER_NOT_FOUND", "User account was not found.");
        }

        var utcNow = timeProvider.GetUtcNow();

        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var tokenHash = tokenService.HashRefreshToken(request.RefreshToken);
            var target = await dbContext.RefreshTokens
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash && rt.UserId == request.UserId, cancellationToken);

            if (target is not null)
            {
                var familyTokens = await dbContext.RefreshTokens
                    .Where(rt => rt.FamilyId == target.FamilyId && rt.RevokedAt == null)
                    .ToListAsync(cancellationToken);

                foreach (var token in familyTokens)
                {
                    token.Revoke(utcNow, "User logged out");
                }

                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Result.Success();
        }

        var activeTokens = await dbContext.RefreshTokens
            .Where(rt => rt.UserId == request.UserId && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(utcNow, "User logged out all sessions");
        }

        user.InvalidateTokens(utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        await cacheService.RemoveAsync(SystemCacheKeys.UserAccess(user.Id), cancellationToken);
        await cacheService.RemoveAsync(SystemCacheKeys.UserPermissions(user.Id), cancellationToken);

        return Result.Success();
    }
}
