using System.Text.Json.Serialization;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Web.Authorization;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.Identity.Application.Menus;
using Chakra.Modules.Identity.Application.Permissions;
using Chakra.Modules.Identity.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Chakra.Modules.Identity.Controllers;

/// <summary>HTTP body payload for creating a menu node.</summary>
public sealed record CreateMenuBody(
    string Code,
    long? ParentId,
    string Title,
    MenuType Type,
    string? Path = null,
    string? Component = null,
    string? Icon = null,
    string? PermissionCode = null,
    int SortOrder = 0,
    bool IsVisible = true);

/// <summary>HTTP body payload for full-replacement PUT menu updates.</summary>
public sealed record UpdateMenuBody(
    long? ParentId,
    string Title,
    [property: JsonRequired] MenuType Type,
    string? Path,
    string? Component,
    string? Icon,
    string? PermissionCode,
    [property: JsonRequired] int SortOrder,
    [property: JsonRequired] bool IsVisible);

/// <summary>
/// Administrative endpoints for managing dynamic navigation menus and action buttons.
/// </summary>
[Route("api/admin/identity/menus")]
public sealed class AdminMenusController(ISender sender) : BaseApiController
{
    /// <summary>Returns the full hierarchical menu tree.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Hierarchical menu node list.</returns>
    [HttpGet]
    [RequirePermission(IdentityPermissions.MenuView)]
    public async Task<IActionResult> GetTree(CancellationToken cancellationToken)
        => FromResult(await sender.Send(new GetMenuTreeQuery(), cancellationToken));

    /// <summary>Creates a new menu node.</summary>
    /// <param name="body">Menu creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created menu node DTO.</returns>
    [HttpPost]
    [RequirePermission(IdentityPermissions.MenuManage)]
    public async Task<IActionResult> Create([FromBody] CreateMenuBody body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(
            new CreateMenuCommand(
                body.Code,
                body.ParentId,
                body.Title,
                body.Type,
                body.Path,
                body.Component,
                body.Icon,
                body.PermissionCode,
                body.SortOrder,
                body.IsVisible),
            cancellationToken));

    /// <summary>Updates an existing menu node.</summary>
    /// <param name="id">Menu ID.</param>
    /// <param name="body">Menu update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated menu node DTO.</returns>
    [HttpPut("{id:long}")]
    [RequirePermission(IdentityPermissions.MenuManage)]
    public async Task<IActionResult> Update(
        [FromRoute] long id,
        [FromBody] UpdateMenuBody body,
        CancellationToken cancellationToken)
        => FromResult(await sender.Send(
            new UpdateMenuCommand(
                id,
                body.ParentId,
                body.Title,
                body.Type,
                body.Path,
                body.Component,
                body.Icon,
                body.PermissionCode,
                body.SortOrder,
                body.IsVisible),
            cancellationToken));

    /// <summary>Soft-deletes a leaf menu node.</summary>
    /// <param name="id">Menu ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpDelete("{id:long}")]
    [RequirePermission(IdentityPermissions.MenuManage)]
    public async Task<IActionResult> Delete([FromRoute] long id, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new DeleteMenuCommand(id), cancellationToken));
}

/// <summary>
/// Administrative endpoint exposing registered permission definitions across modules.
/// </summary>
[Route("api/admin/identity/permissions")]
public sealed class AdminPermissionsController(ISender sender) : BaseApiController
{
    /// <summary>Lists all registered module permission definitions.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of permission metadata definitions.</returns>
    [HttpGet]
    [RequirePermission(IdentityPermissions.PermissionView)]
    public async Task<IActionResult> GetDefinitions(CancellationToken cancellationToken)
        => FromResult(await sender.Send(new GetPermissionDefinitionsQuery(), cancellationToken));
}
