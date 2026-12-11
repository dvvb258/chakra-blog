using Chakra.BuildingBlocks.Web.Authorization;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.Identity.Application.Roles;
using Chakra.Modules.Identity.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Chakra.Modules.Identity.Controllers;

/// <summary>HTTP body payload for creating a role.</summary>
public sealed record CreateRoleBody(string Code, string Name, string? Description = null);

/// <summary>HTTP body payload for updating a role.</summary>
public sealed record UpdateRoleBody(string Name, string? Description = null);

/// <summary>HTTP body payload for assigning permission codes to a role.</summary>
public sealed record AssignRolePermissionsBody(IReadOnlyList<string> PermissionCodes);

/// <summary>HTTP body payload for assigning menu IDs to a role.</summary>
public sealed record AssignRoleMenusBody(IReadOnlyList<long> MenuIds);

/// <summary>
/// Administrative endpoints for RBAC role, permission, and menu assignment management.
/// </summary>
[Route("api/admin/identity/roles")]
public sealed class AdminRolesController(ISender sender) : BaseApiController
{
    /// <summary>Lists all roles along with assigned permissions and menu IDs.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of role DTOs.</returns>
    [HttpGet]
    [RequirePermission(IdentityPermissions.RoleView)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
        => FromResult(await sender.Send(new GetRolesQuery(), cancellationToken));

    /// <summary>Creates a new RBAC role.</summary>
    /// <param name="body">Role creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created role DTO.</returns>
    [HttpPost]
    [RequirePermission(IdentityPermissions.RoleManage)]
    public async Task<IActionResult> Create([FromBody] CreateRoleBody body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new CreateRoleCommand(body.Code, body.Name, body.Description), cancellationToken));

    /// <summary>Updates a role's display metadata.</summary>
    /// <param name="id">Role ID.</param>
    /// <param name="body">Role update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated role DTO.</returns>
    [HttpPut("{id:long}")]
    [RequirePermission(IdentityPermissions.RoleManage)]
    public async Task<IActionResult> Update(
        [FromRoute] long id,
        [FromBody] UpdateRoleBody body,
        CancellationToken cancellationToken)
        => FromResult(await sender.Send(new UpdateRoleCommand(id, body.Name, body.Description), cancellationToken));

    /// <summary>Deletes a custom role.</summary>
    /// <param name="id">Role ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpDelete("{id:long}")]
    [RequirePermission(IdentityPermissions.RoleManage)]
    public async Task<IActionResult> Delete([FromRoute] long id, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new DeleteRoleCommand(id), cancellationToken));

    /// <summary>Replaces permission codes assigned to a role.</summary>
    /// <param name="id">Role ID.</param>
    /// <param name="body">Permission codes payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpPut("{id:long}/permissions")]
    [RequirePermission(IdentityPermissions.RoleManage)]
    public async Task<IActionResult> AssignPermissions(
        [FromRoute] long id,
        [FromBody] AssignRolePermissionsBody body,
        CancellationToken cancellationToken)
        => FromResult(await sender.Send(new AssignRolePermissionsCommand(id, body.PermissionCodes), cancellationToken));

    /// <summary>Replaces navigation menus bound to a role.</summary>
    /// <param name="id">Role ID.</param>
    /// <param name="body">Menu IDs payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpPut("{id:long}/menus")]
    [RequirePermission(IdentityPermissions.RoleManage)]
    public async Task<IActionResult> AssignMenus(
        [FromRoute] long id,
        [FromBody] AssignRoleMenusBody body,
        CancellationToken cancellationToken)
        => FromResult(await sender.Send(new AssignRoleMenusCommand(id, body.MenuIds), cancellationToken));
}
