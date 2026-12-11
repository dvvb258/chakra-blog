using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Roles;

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
public sealed class GetRolesHandler(SystemDbContext dbContext)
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
