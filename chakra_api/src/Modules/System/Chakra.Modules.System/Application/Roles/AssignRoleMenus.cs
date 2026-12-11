using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Roles;

/// <summary>Command replacing navigation menus bound to a role.</summary>
public sealed record AssignRoleMenusCommand(long RoleId, IReadOnlyList<long> MenuIds) : ICommand<Result>;

/// <summary>Validator for <see cref="AssignRoleMenusCommand"/>.</summary>
public sealed class AssignRoleMenusCommandValidator : AbstractValidator<AssignRoleMenusCommand>
{
    /// <summary>Initializes a new instance of the <see cref="AssignRoleMenusCommandValidator"/> class.</summary>
    public AssignRoleMenusCommandValidator()
    {
        RuleFor(x => x.RoleId).GreaterThan(0);
        RuleFor(x => x.MenuIds).NotNull();
        RuleForEach(x => x.MenuIds).GreaterThan(0);
    }
}

/// <summary>Handles <see cref="AssignRoleMenusCommand"/>.</summary>
public sealed class AssignRoleMenusHandler(
    SystemDbContext dbContext,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker) : ICommandHandler<AssignRoleMenusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(AssignRoleMenusCommand request, CancellationToken cancellationToken)
    {
        var role = await dbContext.Roles
            .AsNoTracking()
            .Where(r => r.Id == request.RoleId)
            .Select(r => new { r.Id, r.Code, r.IsSystem })
            .FirstOrDefaultAsync(cancellationToken);
        if (role is null)
        {
            return Result.NotFound("IDENTITY.ROLE_NOT_FOUND", $"Role '{request.RoleId}' was not found.");
        }

        var accessError = await IdentityAuthorityGuard.EnsureCanModifyRoleAsync(
            currentUser,
            permissionChecker,
            role.Code,
            role.IsSystem,
            cancellationToken);
        if (accessError is not null)
        {
            return accessError;
        }

        var menuIds = request.MenuIds.Distinct().ToArray();
        if (menuIds.Length > 0)
        {
            var validCount = await dbContext.Menus.CountAsync(m => menuIds.Contains(m.Id), cancellationToken);
            if (validCount != menuIds.Length)
            {
                return Result.NotFound("IDENTITY.MENU_NOT_FOUND", "One or more specified menus do not exist.");
            }
        }

        var current = await dbContext.RoleMenus
            .Where(rm => rm.RoleId == request.RoleId)
            .ToListAsync(cancellationToken);

        var targetSet = menuIds.ToHashSet();
        var existingSet = current.Select(rm => rm.MenuId).ToHashSet();

        var toRemove = current.Where(rm => !targetSet.Contains(rm.MenuId)).ToList();
        var toAdd = menuIds.Where(menuId => !existingSet.Contains(menuId)).ToList();

        if (toRemove.Count > 0)
        {
            dbContext.RoleMenus.RemoveRange(toRemove);
        }

        foreach (var menuId in toAdd)
        {
            dbContext.RoleMenus.Add(RoleMenu.Create(request.RoleId, menuId));
        }

        if (toRemove.Count > 0 || toAdd.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
