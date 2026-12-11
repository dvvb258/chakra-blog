using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Auth;

/// <summary>
/// Command allowing an authenticated user to change their own password.
/// Revokes all active sessions upon success.
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
/// <param name="CurrentPassword">Current plaintext password.</param>
/// <param name="NewPassword">New plaintext password.</param>
public sealed record ChangePasswordCommand(
    long UserId,
    string CurrentPassword,
    string NewPassword) : ICommand<Result>;

/// <summary>
/// Validator for <see cref="ChangePasswordCommand"/>.
/// </summary>
public sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    /// <summary>Initializes a new instance of the <see cref="ChangePasswordCommandValidator"/> class.</summary>
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(128);
    }
}

/// <summary>
/// Handles <see cref="ChangePasswordCommand"/>.
/// </summary>
public sealed class ChangePasswordHandler(
    SystemDbContext dbContext,
    IPasswordHasher passwordHasher,
    ICacheService cacheService,
    TimeProvider timeProvider)
    : ICommandHandler<ChangePasswordCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

        if (user is null)
        {
            return Result.NotFound("IDENTITY.USER_NOT_FOUND", "User account was not found.");
        }

        if (!passwordHasher.VerifyPassword(request.CurrentPassword, user.PasswordHash))
        {
            return Result.Validation(
                "IDENTITY.INVALID_CURRENT_PASSWORD",
                "Current password is incorrect.");
        }

        var utcNow = timeProvider.GetUtcNow();
        user.ChangePassword(passwordHasher.HashPassword(request.NewPassword), utcNow);

        var activeTokens = await dbContext.RefreshTokens
            .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(utcNow, "Password changed");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await cacheService.RemoveAsync(SystemCacheKeys.UserAccess(user.Id), cancellationToken);

        return Result.Success();
    }
}
