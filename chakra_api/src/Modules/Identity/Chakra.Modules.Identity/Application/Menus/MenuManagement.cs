using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.Identity.Domain.Entities;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Application.Menus;

/// <summary>
/// Administrative hierarchical menu node DTO.
/// </summary>
public sealed record MenuAdminNodeDto(
    long Id,
    string Code,
    long? ParentId,
    string Title,
    MenuType Type,
    string? Path,
    string? Component,
    string? Icon,
    string? PermissionCode,
    int SortOrder,
    bool IsVisible,
    IReadOnlyList<MenuAdminNodeDto> Children);

/// <summary>Query returning the full administrative navigation menu tree.</summary>
public sealed record GetMenuTreeQuery : IQuery<Result<IReadOnlyList<MenuAdminNodeDto>>>;

/// <summary>Handles <see cref="GetMenuTreeQuery"/>.</summary>
public sealed class GetMenuTreeHandler(IdentityDbContext dbContext)
    : IQueryHandler<GetMenuTreeQuery, Result<IReadOnlyList<MenuAdminNodeDto>>>
{
    private const int MaxTreeDepth = 32;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<MenuAdminNodeDto>>> Handle(
        GetMenuTreeQuery request,
        CancellationToken cancellationToken)
    {
        var all = await dbContext.Menus
            .AsNoTracking()
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<MenuAdminNodeDto>>(BuildTree(all, null, new HashSet<long>(), 0));
    }

    private static List<MenuAdminNodeDto> BuildTree(
        List<Menu> items,
        long? parentId,
        HashSet<long> activePath,
        int depth)
    {
        if (depth >= MaxTreeDepth)
        {
            return [];
        }

        var result = new List<MenuAdminNodeDto>();
        foreach (var m in items.Where(m => m.ParentId == parentId).OrderBy(m => m.SortOrder).ThenBy(m => m.Id))
        {
            if (!activePath.Add(m.Id))
            {
                continue;
            }

            var children = BuildTree(items, m.Id, activePath, depth + 1);
            activePath.Remove(m.Id);

            result.Add(new MenuAdminNodeDto(
                m.Id,
                m.Code,
                m.ParentId,
                m.Title,
                m.Type,
                m.Path,
                m.Component,
                m.Icon,
                m.PermissionCode,
                m.SortOrder,
                m.IsVisible,
                children));
        }

        return result;
    }
}

/// <summary>Command to create a new menu node.</summary>
public sealed record CreateMenuCommand(
    string Code,
    long? ParentId,
    string Title,
    MenuType Type,
    string? Path,
    string? Component,
    string? Icon,
    string? PermissionCode,
    int SortOrder,
    bool IsVisible) : ICommand<Result<MenuAdminNodeDto>>;

/// <summary>Validator for <see cref="CreateMenuCommand"/>.</summary>
public sealed class CreateMenuCommandValidator : AbstractValidator<CreateMenuCommand>
{
    /// <summary>Initializes a new instance of the <see cref="CreateMenuCommandValidator"/> class.</summary>
    public CreateMenuCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Path).MaximumLength(256);
        RuleFor(x => x.Component).MaximumLength(256);
        RuleFor(x => x.Icon).MaximumLength(64);
        RuleFor(x => x.PermissionCode).MaximumLength(128);
    }
}

/// <summary>Handles <see cref="CreateMenuCommand"/>.</summary>
public sealed class CreateMenuHandler(
    IdentityDbContext dbContext,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders)
    : ICommandHandler<CreateMenuCommand, Result<MenuAdminNodeDto>>
{
    private const int MaxTreeDepth = 32;

    /// <inheritdoc />
    public async Task<Result<MenuAdminNodeDto>> Handle(CreateMenuCommand request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim();
        if (await dbContext.Menus.AnyAsync(m => m.Code == code, cancellationToken))
        {
            return Result<MenuAdminNodeDto>.Conflict("IDENTITY.MENU_CODE_EXISTS", $"Menu code '{code}' already exists.");
        }

        if (request.ParentId.HasValue)
        {
            var parentLinks = await dbContext.Menus
                .AsNoTracking()
                .Select(m => new { m.Id, m.ParentId })
                .ToDictionaryAsync(m => m.Id, m => m.ParentId, cancellationToken);

            var depthCheck = MenuValidationHelper.ValidateAncestorChain(
                movingNodeId: null,
                request.ParentId.Value,
                parentLinks,
                MaxTreeDepth,
                out var parentDepth);
            if (depthCheck is not null)
            {
                return Result<MenuAdminNodeDto>.FromFailure(depthCheck);
            }

            if (parentDepth + 1 > MaxTreeDepth)
            {
                return Result<MenuAdminNodeDto>.Validation(
                    "IDENTITY.MENU_DEPTH_EXCEEDED",
                    $"Menu hierarchy depth cannot exceed {MaxTreeDepth} levels.");
            }
        }

        var permissionValidation = MenuValidationHelper.ValidatePermissionCode(request.PermissionCode, permissionProviders);
        if (permissionValidation is not null)
        {
            return Result<MenuAdminNodeDto>.FromFailure(permissionValidation);
        }

        var menu = Menu.Create(
            code,
            request.ParentId,
            request.Title,
            request.Type,
            request.Path,
            request.Component,
            request.Icon,
            request.PermissionCode,
            request.SortOrder,
            request.IsVisible);

        dbContext.Menus.Add(menu);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new MenuAdminNodeDto(
            menu.Id,
            menu.Code,
            menu.ParentId,
            menu.Title,
            menu.Type,
            menu.Path,
            menu.Component,
            menu.Icon,
            menu.PermissionCode,
            menu.SortOrder,
            menu.IsVisible,
            []));
    }
}

/// <summary>Command to update an existing menu node (full replacement PUT semantics).</summary>
public sealed record UpdateMenuCommand(
    long MenuId,
    long? ParentId,
    string Title,
    MenuType Type,
    string? Path,
    string? Component,
    string? Icon,
    string? PermissionCode,
    int SortOrder,
    bool IsVisible) : ICommand<Result<MenuAdminNodeDto>>;

/// <summary>Validator for <see cref="UpdateMenuCommand"/>.</summary>
public sealed class UpdateMenuCommandValidator : AbstractValidator<UpdateMenuCommand>
{
    /// <summary>Initializes a new instance of the <see cref="UpdateMenuCommandValidator"/> class.</summary>
    public UpdateMenuCommandValidator()
    {
        RuleFor(x => x.MenuId).GreaterThan(0);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Path).MaximumLength(256);
        RuleFor(x => x.Component).MaximumLength(256);
        RuleFor(x => x.Icon).MaximumLength(64);
        RuleFor(x => x.PermissionCode).MaximumLength(128);
    }
}

/// <summary>Handles <see cref="UpdateMenuCommand"/>.</summary>
public sealed class UpdateMenuHandler(
    IdentityDbContext dbContext,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders)
    : ICommandHandler<UpdateMenuCommand, Result<MenuAdminNodeDto>>
{
    private const int MaxTreeDepth = 32;

    /// <inheritdoc />
    public async Task<Result<MenuAdminNodeDto>> Handle(UpdateMenuCommand request, CancellationToken cancellationToken)
    {
        var menu = await dbContext.Menus.FirstOrDefaultAsync(m => m.Id == request.MenuId, cancellationToken);
        if (menu is null)
        {
            return Result<MenuAdminNodeDto>.NotFound("IDENTITY.MENU_NOT_FOUND", $"Menu '{request.MenuId}' was not found.");
        }

        if (request.ParentId == menu.Id)
        {
            return Result<MenuAdminNodeDto>.Validation("IDENTITY.INVALID_PARENT_MENU", "A menu cannot be its own parent.");
        }

        if (request.ParentId.HasValue)
        {
            var parentLinks = await dbContext.Menus
                .AsNoTracking()
                .Select(m => new { m.Id, m.ParentId })
                .ToDictionaryAsync(m => m.Id, m => m.ParentId, cancellationToken);

            var ancestorCheck = MenuValidationHelper.ValidateAncestorChain(
                menu.Id,
                request.ParentId.Value,
                parentLinks,
                MaxTreeDepth,
                out var parentDepth);
            if (ancestorCheck is not null)
            {
                return Result<MenuAdminNodeDto>.FromFailure(ancestorCheck);
            }

            var subtreeDepth = MenuValidationHelper.ComputeSubtreeDepth(menu.Id, parentLinks, MaxTreeDepth);
            if (parentDepth + subtreeDepth > MaxTreeDepth)
            {
                return Result<MenuAdminNodeDto>.Validation(
                    "IDENTITY.MENU_DEPTH_EXCEEDED",
                    $"Moving this subtree would exceed maximum menu depth of {MaxTreeDepth} levels.");
            }
        }

        var permissionValidation = MenuValidationHelper.ValidatePermissionCode(request.PermissionCode, permissionProviders);
        if (permissionValidation is not null)
        {
            return Result<MenuAdminNodeDto>.FromFailure(permissionValidation);
        }

        menu.Update(
            request.ParentId,
            request.Title,
            request.Type,
            request.Path,
            request.Component,
            request.Icon,
            request.PermissionCode,
            request.SortOrder,
            request.IsVisible);

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new MenuAdminNodeDto(
            menu.Id,
            menu.Code,
            menu.ParentId,
            menu.Title,
            menu.Type,
            menu.Path,
            menu.Component,
            menu.Icon,
            menu.PermissionCode,
            menu.SortOrder,
            menu.IsVisible,
            []));
    }
}

internal static class MenuValidationHelper
{
    internal static Result? ValidateAncestorChain(
        long? movingNodeId,
        long targetParentId,
        Dictionary<long, long?> parentLinks,
        int maxDepth,
        out int parentDepth)
    {
        parentDepth = 0;
        if (!parentLinks.ContainsKey(targetParentId))
        {
            return Result.NotFound("IDENTITY.PARENT_MENU_NOT_FOUND", "Parent menu was not found.");
        }

        var visited = new HashSet<long>();
        if (movingNodeId.HasValue)
        {
            visited.Add(movingNodeId.Value);
        }

        long? cursor = targetParentId;
        while (cursor.HasValue)
        {
            if (!visited.Add(cursor.Value))
            {
                return Result.Validation(
                    "IDENTITY.MENU_CYCLE_DETECTED",
                    "Cannot move a menu under itself or one of its descendants.");
            }

            if (++parentDepth > maxDepth)
            {
                return Result.Validation(
                    "IDENTITY.MENU_DEPTH_EXCEEDED",
                    $"Menu hierarchy depth cannot exceed {maxDepth} levels.");
            }

            cursor = parentLinks.TryGetValue(cursor.Value, out var nextParentId) ? nextParentId : null;
        }

        return null;
    }

    internal static int ComputeSubtreeDepth(
        long rootId,
        Dictionary<long, long?> parentLinks,
        int maxDepth)
    {
        var childrenLookup = parentLinks
            .Where(kvp => kvp.Value.HasValue)
            .GroupBy(kvp => kvp.Value!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList());

        var visited = new HashSet<long> { rootId };
        var queue = new Queue<(long Id, int Depth)>();
        queue.Enqueue((rootId, 1));
        var maxSeen = 1;

        while (queue.Count > 0)
        {
            var (currentId, depth) = queue.Dequeue();
            if (depth > maxSeen)
            {
                maxSeen = depth;
            }

            if (depth > maxDepth || !childrenLookup.TryGetValue(currentId, out var children))
            {
                continue;
            }

            foreach (var childId in children)
            {
                if (visited.Add(childId))
                {
                    queue.Enqueue((childId, depth + 1));
                }
            }
        }

        return maxSeen;
    }

    internal static Result? ValidatePermissionCode(
        string? permissionCode,
        IEnumerable<IPermissionDefinitionProvider> permissionProviders)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            return null;
        }

        var trimmed = permissionCode.Trim();
        var validCodes = permissionProviders
            .SelectMany(p => p.GetPermissions())
            .Select(p => p.Code)
            .ToHashSet(StringComparer.Ordinal);

        if (!validCodes.Contains(trimmed))
        {
            return Result.Validation(
                "IDENTITY.UNKNOWN_PERMISSION_CODE",
                $"Unknown permission code '{trimmed}'.");
        }

        return null;
    }
}

/// <summary>Command to soft-delete a leaf menu node.</summary>
public sealed record DeleteMenuCommand(long MenuId) : ICommand<Result>;

/// <summary>Handles <see cref="DeleteMenuCommand"/>.</summary>
public sealed class DeleteMenuHandler(IdentityDbContext dbContext) : ICommandHandler<DeleteMenuCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteMenuCommand request, CancellationToken cancellationToken)
    {
        var menu = await dbContext.Menus.FirstOrDefaultAsync(m => m.Id == request.MenuId, cancellationToken);
        if (menu is null)
        {
            return Result.NotFound("IDENTITY.MENU_NOT_FOUND", $"Menu '{request.MenuId}' was not found.");
        }

        if (await dbContext.Menus.AnyAsync(m => m.ParentId == menu.Id, cancellationToken))
        {
            return Result.Conflict("IDENTITY.MENU_HAS_CHILDREN", "Delete child menus before removing this parent menu.");
        }

        var roleMenus = await dbContext.RoleMenus.Where(rm => rm.MenuId == menu.Id).ToListAsync(cancellationToken);
        dbContext.RoleMenus.RemoveRange(roleMenus);
        menu.SoftDelete();

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
