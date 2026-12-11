using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Domain.Constants;
using Chakra.Modules.Identity.Domain.Entities;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Application.Roles;

/// <summary>
/// Administrative role DTO with assigned permission codes and menu IDs.
/// </summary>
public sealed record RoleDto(
    long Id,
    string Code,
    string Name,
    string? Description,
    bool IsSystem,
    IReadOnlyList<string> PermissionCodes,
    IReadOnlyList<long> MenuIds);

/// <summary>
/// Query listing all non-deleted roles with their permission and menu bindings.
/// </summary>
public sealed record GetRolesQuery : IQuery<Result<IReadOnlyList<RoleDto>>>;

/// <summary>
/// Handles <see cref="GetRolesQuery"/>.
/// </summary>
public sealed class GetRolesHandler(IdentityDbContext dbContext)
    : IQueryHandler<GetRolesQuery, Result<IReadOnlyList<RoleDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(GetRolesQuery request, CancellationToken cancellationToken)
    {
        var roles = await dbContext.Roles
            .AsNoTracking()
            .OrderBy(r => r.Id)
            .ToListAsync(cancellationToken);

        var roleIds = roles.Select(r => r.Id).ToArray();
        var permMap = await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => roleIds.Contains(rp.RoleId))
            .GroupBy(rp => rp.RoleId)
            .ToDictionaryAsync(
                g => g.Key,
                g => (IReadOnlyList<string>)g.Select(x => x.PermissionCode).OrderBy(x => x).ToList(),
                cancellationToken);

        var menuMap = await dbContext.RoleMenus
            .AsNoTracking()
            .Where(rm => roleIds.Contains(rm.RoleId))
            .GroupBy(rm => rm.RoleId)
            .ToDictionaryAsync(
                g => g.Key,
                g => (IReadOnlyList<long>)g.Select(x => x.MenuId).OrderBy(x => x).ToList(),
                cancellationToken);

        var result = roles.Select(r => new RoleDto(
            r.Id,
            r.Code,
            r.Name,
            r.Description,
            r.IsSystem,
            permMap.GetValueOrDefault(r.Id, []),
            menuMap.GetValueOrDefault(r.Id, [])))
            .ToList();

        return Result.Success<IReadOnlyList<RoleDto>>(result);
    }
}

/// <summary>Command to create a new RBAC role.</summary>
public sealed record CreateRoleCommand(string Code, string Name, string? Description) : ICommand<Result<RoleDto>>;

/// <summary>Validator for <see cref="CreateRoleCommand"/>.</summary>
public sealed class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    /// <summary>Initializes a new instance of the <see cref="CreateRoleCommandValidator"/> class.</summary>
    public CreateRoleCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(64).Matches(@"^[a-zA-Z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Description).MaximumLength(512);
    }
}

/// <summary>Handles <see cref="CreateRoleCommand"/>.</summary>
public sealed class CreateRoleHandler(IdentityDbContext dbContext) : ICommandHandler<CreateRoleCommand, Result<RoleDto>>
{
    /// <inheritdoc />
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim().ToLowerInvariant();
        if (await dbContext.Roles.AnyAsync(r => r.Code == code, cancellationToken))
        {
            return Result<RoleDto>.Conflict("IDENTITY.ROLE_CODE_EXISTS", $"Role code '{code}' already exists.");
        }

        var role = Role.Create(code, request.Name, request.Description);
        dbContext.Roles.Add(role);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new RoleDto(role.Id, role.Code, role.Name, role.Description, role.IsSystem, [], []));
    }
}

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
    IdentityDbContext dbContext,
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

        if (string.Equals(role.Code, IdentityRoleCodes.SuperAdmin, StringComparison.Ordinal))
        {
            return Result<RoleDto>.Failure("IDENTITY.SYSTEM_ROLE_LOCKED", "The built-in super_admin role cannot be modified.");
        }

        if (role.IsSystem)
        {
            var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(currentUser, permissionChecker, cancellationToken);
            if (!IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
            {
                return Result<RoleDto>.Forbidden("IDENTITY.SYSTEM_ROLE_LOCKED", "Only super-administrators can modify built-in system roles.");
            }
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

/// <summary>Command to soft-delete a custom role.</summary>
public sealed record DeleteRoleCommand(long RoleId) : ICommand<Result>;

/// <summary>Handles <see cref="DeleteRoleCommand"/>.</summary>
public sealed class DeleteRoleHandler(
    IdentityDbContext dbContext,
    IIdentityCacheInvalidator cacheInvalidator) : ICommandHandler<DeleteRoleCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteRoleCommand request, CancellationToken cancellationToken)
    {
        var role = await dbContext.Roles.FirstOrDefaultAsync(r => r.Id == request.RoleId, cancellationToken);
        if (role is null)
        {
            return Result.NotFound("IDENTITY.ROLE_NOT_FOUND", $"Role '{request.RoleId}' was not found.");
        }

        if (role.IsSystem)
        {
            return Result.Failure("IDENTITY.SYSTEM_ROLE_LOCKED", "Built-in system roles cannot be deleted.");
        }

        var affectedUserIds = await dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.RoleId == role.Id)
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var userRoles = await dbContext.UserRoles.Where(ur => ur.RoleId == role.Id).ToListAsync(cancellationToken);
        var roleMenus = await dbContext.RoleMenus.Where(rm => rm.RoleId == role.Id).ToListAsync(cancellationToken);
        var rolePerms = await dbContext.RolePermissions.Where(rp => rp.RoleId == role.Id).ToListAsync(cancellationToken);

        dbContext.UserRoles.RemoveRange(userRoles);
        dbContext.RoleMenus.RemoveRange(roleMenus);
        dbContext.RolePermissions.RemoveRange(rolePerms);
        role.SoftDelete();

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var userId in affectedUserIds)
        {
            await cacheInvalidator.InvalidateUserPermissionsAsync(userId, cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>Command replacing permission codes granted to a role.</summary>
public sealed record AssignRolePermissionsCommand(long RoleId, IReadOnlyList<string> PermissionCodes) : ICommand<Result>;

/// <summary>Validator for <see cref="AssignRolePermissionsCommand"/>.</summary>
public sealed class AssignRolePermissionsCommandValidator : AbstractValidator<AssignRolePermissionsCommand>
{
    /// <summary>Initializes a new instance of the <see cref="AssignRolePermissionsCommandValidator"/> class.</summary>
    public AssignRolePermissionsCommandValidator()
    {
        RuleFor(x => x.RoleId).GreaterThan(0);
        RuleFor(x => x.PermissionCodes).NotNull();
        RuleForEach(x => x.PermissionCodes).NotEmpty().MaximumLength(128);
    }
}

/// <summary>Handles <see cref="AssignRolePermissionsCommand"/> and evicts affected user permission caches.</summary>
public sealed class AssignRolePermissionsHandler(
    IdentityDbContext dbContext,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders,
    ICurrentUser currentUser,
    IPermissionChecker permissionChecker,
    IIdentityCacheInvalidator cacheInvalidator) : ICommandHandler<AssignRolePermissionsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(AssignRolePermissionsCommand request, CancellationToken cancellationToken)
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

        if (string.Equals(role.Code, IdentityRoleCodes.SuperAdmin, StringComparison.Ordinal))
        {
            return Result.Failure("IDENTITY.SYSTEM_ROLE_LOCKED", "Permissions of the built-in super_admin role cannot be modified.");
        }

        var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(
            currentUser,
            permissionChecker,
            cancellationToken);
        var isSuperAdmin = IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms);

        if (role.IsSystem && !isSuperAdmin)
        {
            return Result.Forbidden("IDENTITY.SYSTEM_ROLE_LOCKED", "Only super-administrators can modify permissions of built-in system roles.");
        }

        var validCodes = permissionProviders
            .SelectMany(p => p.GetPermissions())
            .Select(p => p.Code)
            .ToHashSet(StringComparer.Ordinal);

        var requestedCodes = request.PermissionCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var invalidCodes = requestedCodes.Where(c => !validCodes.Contains(c)).ToArray();
        if (invalidCodes.Length > 0)
        {
            return Result.Validation(
                "IDENTITY.UNKNOWN_PERMISSION_CODE",
                $"Unknown permission codes: {string.Join(", ", invalidCodes)}.");
        }

        var current = await dbContext.RolePermissions
            .Where(rp => rp.RoleId == request.RoleId)
            .ToListAsync(cancellationToken);

        if (!isSuperAdmin)
        {
            var unownedRequested = requestedCodes.Where(c => !callerPerms.Contains(c)).ToArray();
            var unownedExisting = current.Select(rp => rp.PermissionCode).Where(c => !callerPerms.Contains(c)).ToArray();
            if (unownedRequested.Length > 0 || unownedExisting.Length > 0)
            {
                return Result.Forbidden(
                    "IDENTITY.PRIVILEGE_ESCALATION",
                    "You cannot grant or revoke permissions that you do not possess.");
            }
        }

        var targetSet = requestedCodes.ToHashSet(StringComparer.Ordinal);
        var existingSet = current.Select(rp => rp.PermissionCode).ToHashSet(StringComparer.Ordinal);

        var toRemove = current.Where(rp => !targetSet.Contains(rp.PermissionCode)).ToList();
        var toAdd = requestedCodes.Where(code => !existingSet.Contains(code)).ToList();

        if (toRemove.Count > 0)
        {
            dbContext.RolePermissions.RemoveRange(toRemove);
        }

        foreach (var code in toAdd)
        {
            dbContext.RolePermissions.Add(RolePermission.Create(request.RoleId, code));
        }

        if (toRemove.Count > 0 || toAdd.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await cacheInvalidator.InvalidateUsersByRoleAsync(request.RoleId, cancellationToken);
        }

        return Result.Success();
    }
}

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
    IdentityDbContext dbContext,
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

        if (string.Equals(role.Code, IdentityRoleCodes.SuperAdmin, StringComparison.Ordinal))
        {
            return Result.Failure("IDENTITY.SYSTEM_ROLE_LOCKED", "Menus of the built-in super_admin role cannot be modified.");
        }

        if (role.IsSystem)
        {
            var callerPerms = await IdentityAuthorityGuard.GetCallerPermissionsAsync(currentUser, permissionChecker, cancellationToken);
            if (!IdentityAuthorityGuard.IsSuperAdminCaller(callerPerms))
            {
                return Result.Forbidden("IDENTITY.SYSTEM_ROLE_LOCKED", "Only super-administrators can modify menus of built-in system roles.");
            }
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
