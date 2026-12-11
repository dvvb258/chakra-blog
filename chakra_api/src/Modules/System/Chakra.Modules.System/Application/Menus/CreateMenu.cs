using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Menus;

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
    SystemDbContext dbContext,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders)
    : ICommandHandler<CreateMenuCommand, Result<MenuAdminNodeDto>>
{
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

            var depthCheck = MenuHierarchyHelper.ValidateAncestorChain(
                movingNodeId: null,
                request.ParentId.Value,
                parentLinks,
                out var parentDepth);
            if (depthCheck is not null)
            {
                return Result<MenuAdminNodeDto>.FromFailure(depthCheck);
            }

            if (parentDepth + 1 > MenuHierarchyHelper.MaxTreeDepth)
            {
                return Result<MenuAdminNodeDto>.Validation(
                    "IDENTITY.MENU_DEPTH_EXCEEDED",
                    $"Menu hierarchy depth cannot exceed {MenuHierarchyHelper.MaxTreeDepth} levels.");
            }
        }

        var permissionValidation = MenuHierarchyHelper.ValidatePermissionCode(request.PermissionCode, permissionProviders);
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
