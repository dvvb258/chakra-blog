using System.Text.Json.Serialization;
using Chakra.BuildingBlocks.Web.Authorization;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.Identity.Application.Users;
using Chakra.Modules.Identity.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Chakra.Modules.Identity.Controllers;

/// <summary>HTTP body payload for creating a user.</summary>
public sealed record CreateUserBody(
    string Username,
    string Password,
    string Nickname,
    string? Email = null,
    string? Avatar = null,
    bool IsSuperAdmin = false,
    IReadOnlyList<long>? RoleIds = null);

/// <summary>HTTP body payload for full-replacement PUT user updates.</summary>
public sealed record UpdateUserBody(
    string Nickname,
    string? Email,
    string? Avatar,
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] bool IsSuperAdmin);

/// <summary>HTTP body payload for assigning user roles.</summary>
public sealed record SetUserRolesBody(IReadOnlyList<long> RoleIds);

/// <summary>
/// Administrative endpoints for user account management.
/// </summary>
[Route("api/admin/identity/users")]
public sealed class AdminUsersController(ISender sender) : BaseApiController
{
    /// <summary>Queries paginated user accounts.</summary>
    /// <param name="keyword">Optional username/nickname/email filter.</param>
    /// <param name="isActive">Optional active status filter.</param>
    /// <param name="pageIndex">1-based page index.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged list of user items.</returns>
    [HttpGet]
    [RequirePermission(IdentityPermissions.UserView)]
    public async Task<IActionResult> GetPaged(
        [FromQuery] string? keyword = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => FromResult(await sender.Send(new GetUsersQuery(keyword, isActive, pageIndex, pageSize), cancellationToken));

    /// <summary>Creates a new user account.</summary>
    /// <param name="body">User creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created user summary DTO.</returns>
    [HttpPost]
    [RequirePermission(IdentityPermissions.UserManage)]
    public async Task<IActionResult> Create([FromBody] CreateUserBody body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(
            new CreateUserCommand(body.Username, body.Password, body.Nickname, body.Email, body.Avatar, body.IsSuperAdmin, body.RoleIds),
            cancellationToken));

    /// <summary>Updates an existing user account.</summary>
    /// <param name="id">User ID.</param>
    /// <param name="body">User update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated user summary DTO.</returns>
    [HttpPut("{id:long}")]
    [RequirePermission(IdentityPermissions.UserManage)]
    public async Task<IActionResult> Update(
        [FromRoute] long id,
        [FromBody] UpdateUserBody body,
        CancellationToken cancellationToken)
        => FromResult(await sender.Send(
            new UpdateUserCommand(id, body.Nickname, body.Email, body.Avatar, body.IsActive, body.IsSuperAdmin),
            cancellationToken));

    /// <summary>Replaces roles assigned to a user.</summary>
    /// <param name="id">User ID.</param>
    /// <param name="body">Role IDs payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpPut("{id:long}/roles")]
    [RequirePermission(IdentityPermissions.UserManage)]
    public async Task<IActionResult> SetRoles(
        [FromRoute] long id,
        [FromBody] SetUserRolesBody body,
        CancellationToken cancellationToken)
        => FromResult(await sender.Send(new SetUserRolesCommand(id, body.RoleIds), cancellationToken));

    /// <summary>Soft-deletes a user account and revokes active tokens.</summary>
    /// <param name="id">User ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpDelete("{id:long}")]
    [RequirePermission(IdentityPermissions.UserManage)]
    public async Task<IActionResult> Delete([FromRoute] long id, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new DeleteUserCommand(id), cancellationToken));
}
