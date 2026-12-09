using Identity.Application.Users.DTOs;
using Identity.Domain.Enums;
using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 更新系统菜单命令处理器
/// </summary>
public sealed class UpdateMenuCommandHandler : ICommandHandler<UpdateMenuCommand, MenuDto>
{
    private readonly IdentityDbContext _dbContext;

    public UpdateMenuCommandHandler(IdentityDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<MenuDto> Handle(UpdateMenuCommand command, CancellationToken cancellationToken)
    {
        var menu = await _dbContext.Menus
            .FirstOrDefaultAsync(m => m.Id == command.Id && !m.IsDeleted, cancellationToken);

        if (menu == null)
        {
            throw new NotFoundException("Menu", command.Id);
        }

        var req = command.Request;

        if (string.IsNullOrWhiteSpace(req.Name))
        {
            throw new BusinessException("菜单名称不能为空", 400);
        }

        var menuType = req.Type.HasValue && Enum.IsDefined(typeof(MenuType), req.Type.Value)
            ? (MenuType)req.Type.Value
            : menu.Type;

        if (menuType != MenuType.Button && string.IsNullOrWhiteSpace(req.Path))
        {
            throw new BusinessException("路由路径不能为空", 400);
        }

        // 避免单跳与多跳循环成环：父级不能是自身或任意下级子孙菜单
        if (req.ParentId.HasValue && req.ParentId.Value > 0)
        {
            if (req.ParentId.Value == menu.Id)
            {
                throw new BusinessException("菜单的父级不能设置为自身", 400);
            }

            var menuParents = await _dbContext.Menus
                .AsNoTracking()
                .Where(m => !m.IsDeleted)
                .ToDictionaryAsync(m => m.Id, m => m.ParentId, cancellationToken);

            if (!menuParents.ContainsKey(req.ParentId.Value))
            {
                throw new BusinessException("指定的父级菜单不存在或已被删除", 400);
            }

            var visited = new HashSet<long> { menu.Id };
            long? cursor = req.ParentId.Value;
            while (cursor.HasValue && cursor.Value > 0)
            {
                if (!visited.Add(cursor.Value))
                {
                    throw new BusinessException("不能将菜单的父级设置为自身或下级子菜单，以免造成层级循环", 400);
                }

                cursor = menuParents.TryGetValue(cursor.Value, out var nextParentId) ? nextParentId : null;
            }
        }

        var permCode = MenuPermissionHelper.Resolve(menuType, req.Path, req.PermissionCode);

        var parentId = req.ParentId is > 0 ? req.ParentId : null;

        menu.Update(
            name: req.Name.Trim(),
            path: req.Path?.Trim() ?? string.Empty,
            permissionCode: permCode,
            parentId: parentId,
            icon: req.Icon?.Trim(),
            sort: req.Sort,
            isHidden: menuType == MenuType.Button || req.IsHidden,
            type: menuType);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new MenuDto
        {
            Id = menu.Id,
            ParentId = menu.ParentId,
            Name = menu.Name,
            Path = menu.Path,
            PermissionCode = menu.PermissionCode,
            Icon = menu.Icon,
            Sort = menu.Sort,
            IsHidden = menu.IsHidden,
            Type = (int)menu.Type,
            Children = [],
        };
    }
}
