using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Menus;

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
    SystemDbContext dbContext,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders)
    : ICommandHandler<UpdateMenuCommand, Result<MenuAdminNodeDto>>
{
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

            var ancestorCheck = MenuHierarchyHelper.ValidateAncestorChain(
                menu.Id,
                request.ParentId.Value,
                parentLinks,
                out var parentDepth);
            if (ancestorCheck is not null)
            {
                return Result<MenuAdminNodeDto>.FromFailure(ancestorCheck);
            }

            var subtreeDepth = MenuHierarchyHelper.ComputeSubtreeDepth(menu.Id, parentLinks);
            if (parentDepth + subtreeDepth > MenuHierarchyHelper.MaxTreeDepth)
            {
                return Result<MenuAdminNodeDto>.Validation(
                    "IDENTITY.MENU_DEPTH_EXCEEDED",
                    $"Moving this subtree would exceed maximum menu depth of {MenuHierarchyHelper.MaxTreeDepth} levels.");
            }
        }

        var permissionValidation = MenuHierarchyHelper.ValidatePermissionCode(request.PermissionCode, permissionProviders);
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
