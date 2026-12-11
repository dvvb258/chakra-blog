using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Roles;

/// <summary>Command to update role metadata.</summary>
public sealed record UpdateRoleCommand(long RoleId, string Name, string? Description) : ICommand<Result<RoleDto>>;

/// <summary>Validator for <see cref="UpdateRoleCommand"/>.</summary>
public sealed class UpdateRoleCommandValidator : AbstractValidator<UpdateRoleCommand>
{
    /// <summary>Initializes a new instance of the <see cref="UpdateRoleCommandValidator"/> class.</summary>
    public UpdateRoleCommandValidator()
    {
        RuleFor(x => x.RoleId).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Description).MaximumLength(512);
    }
}

/// <summary>Handles <see cref="UpdateRoleCommand"/>.</summary>
public sealed class UpdateRoleHandler(
    SystemDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker) : ICommandHandler<UpdateRoleCommand, Result<RoleDto>>
{
    /// <inheritdoc />
    public async Task<Result<RoleDto>> Handle(UpdateRoleCommand request, CancellationToken cancellationToken)
    {
        var role = await dbContext.Roles.FirstOrDefaultAsync(r => r.Id == request.RoleId, cancellationToken);
        if (role is null)
        {
            return Result<RoleDto>.NotFound("IDENTITY.ROLE_NOT_FOUND", $"Role '{request.RoleId}' was not found.");
        }

        var accessError = await IdentityAuthorityGuard.EnsureCanModifyRoleAsync(
            currentUser,
            permissionChecker,
            role.Code,
            role.IsSystem,
            cancellationToken);
        if (accessError is not null)
        {
            return Result<RoleDto>.FromFailure(accessError);
        }

        role.Update(request.Name, request.Description);
        await dbContext.SaveChangesAsync(cancellationToken);

        var perms = await dbContext.RolePermissions.AsNoTracking()
            .Where(rp => rp.RoleId == role.Id).Select(rp => rp.PermissionCode).OrderBy(x => x).ToListAsync(cancellationToken);
        var menus = await dbContext.RoleMenus.AsNoTracking()
            .Where(rm => rm.RoleId == role.Id).Select(rm => rm.MenuId).OrderBy(x => x).ToListAsync(cancellationToken);

        return Result.Success(new RoleDto(role.Id, role.Code, role.Name, role.Description, role.IsSystem, perms, menus));
    }
}
