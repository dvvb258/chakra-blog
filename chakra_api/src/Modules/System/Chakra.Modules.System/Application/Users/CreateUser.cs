using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Common;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Users;

/// <summary>
/// Command to create a new user account and optionally bind initial roles.
/// </summary>
public sealed record CreateUserCommand(
    string Username,
    string Password,
    string Nickname,
    string? Email,
    string? Avatar,
    bool IsSuperAdmin,
    IReadOnlyList<long>? RoleIds = null) : ICommand<Result<UserSummaryDto>>;

/// <summary>
/// Validator for <see cref="CreateUserCommand"/>.
/// </summary>
public sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    /// <summary>Initializes a new instance of the <see cref="CreateUserCommandValidator"/> class.</summary>
    public CreateUserCommandValidator()
    {
        RuleFor(x => x.Username)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(64)
            .Matches(@"^[a-zA-Z0-9._-]+$");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x.Nickname).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Email)
            .Must(email => string.IsNullOrWhiteSpace(email) || UrlSafety.IsSafeEmail(email))
            .WithMessage("Invalid email address format.");
        RuleFor(x => x.Avatar)
            .Must(avatar => string.IsNullOrWhiteSpace(avatar) || UrlSafety.IsSafeHttpOrRelativePath(avatar))
            .WithMessage("Avatar must be a safe relative path or HTTP(S) URL.");
    }
}

/// <summary>
/// Handles <see cref="CreateUserCommand"/>.
/// </summary>
public sealed class CreateUserHandler(
    SystemDbContext dbContext,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    TimeProvider timeProvider)
    : ICommandHandler<CreateUserCommand, Result<UserSummaryDto>>
{
    /// <inheritdoc />
    public async Task<Result<UserSummaryDto>> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(
            currentUser,
            permissionChecker,
            cancellationToken);

        if (request.IsSuperAdmin && !IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
        {
            return Result<UserSummaryDto>.Forbidden(
                "IDENTITY.FORBIDDEN_SUPER_ADMIN",
                "Only active super-administrators can create super-admin accounts.");
        }

        var normalizedUsername = request.Username.Trim().ToLowerInvariant();
        if (await dbContext.Users.AnyAsync(u => u.Username == normalizedUsername, cancellationToken))
        {
            return Result<UserSummaryDto>.Conflict(
                "IDENTITY.USERNAME_EXISTS",
                $"Username '{normalizedUsername}' is already taken.");
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            if (await dbContext.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken))
            {
                return Result<UserSummaryDto>.Conflict(
                    "IDENTITY.EMAIL_EXISTS",
                    $"Email '{normalizedEmail}' is already in use.");
            }
        }

        var roleIds = request.RoleIds?.Distinct().ToArray() ?? [];
        var roleValidation = await IdentityAuthorityGuard.ValidateRoleAssignmentAsync(
            dbContext,
            callerPerms,
            roleIds,
            request.IsSuperAdmin,
            cancellationToken);
        if (roleValidation is not null)
        {
            return Result<UserSummaryDto>.FromFailure(roleValidation);
        }

        var user = User.Create(
            normalizedUsername,
            passwordHasher.HashPassword(request.Password),
            request.Nickname,
            request.Email,
            request.Avatar,
            request.IsSuperAdmin,
            timeProvider.GetUtcNow());

        dbContext.Users.Add(user);
        foreach (var roleId in roleIds)
        {
            dbContext.UserRoles.Add(UserRole.Create(user.Id, roleId));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new UserSummaryDto(
            user.Id,
            user.Username,
            user.Nickname,
            user.Email,
            user.Avatar,
            user.IsActive));
    }
}
