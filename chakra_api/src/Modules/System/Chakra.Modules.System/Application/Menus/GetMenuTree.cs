using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Menus;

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
public sealed class GetMenuTreeHandler(SystemDbContext dbContext)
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
