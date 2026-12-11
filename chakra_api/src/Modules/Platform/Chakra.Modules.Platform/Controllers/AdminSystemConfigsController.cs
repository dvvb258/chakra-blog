using System.Text.Json.Serialization;
using Chakra.BuildingBlocks.Web.Authorization;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.Platform.Application.Configs;
using Chakra.Modules.Platform.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Chakra.Modules.Platform.Controllers;

/// <summary>
/// HTTP body payload for full-replacement PUT system configuration updates.
/// </summary>
/// <param name="Value">Configuration value.</param>
/// <param name="Group">Logical group name.</param>
/// <param name="Description">Optional description.</param>
/// <param name="IsPublic">Public visibility flag.</param>
/// <param name="ExpectedVersion">Optional concurrency version.</param>
public sealed record UpsertSystemConfigBody(
    string Value,
    string Group,
    string? Description,
    [property: JsonRequired] bool IsPublic,
    int? ExpectedVersion = null);

/// <summary>
/// Administrative endpoints for managing platform system configuration entries.
/// </summary>
[Route("api/admin/platform/configs")]
public sealed class AdminSystemConfigsController(ISender sender) : BaseApiController
{
    /// <summary>
    /// Queries paginated system configuration entries for administrators.
    /// </summary>
    /// <param name="group">Optional group filter.</param>
    /// <param name="keyword">Optional keyword filter.</param>
    /// <param name="pageIndex">1-based page index.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged list of configuration DTOs.</returns>
    [HttpGet]
    [RequirePermission(PlatformPermissions.ConfigView)]
    public async Task<IActionResult> GetPaged(
        [FromQuery] string? group,
        [FromQuery] string? keyword,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => FromResult(await sender.Send(new GetSystemConfigsQuery(group, keyword, pageIndex, pageSize), cancellationToken));

    /// <summary>
    /// Creates or updates a system configuration entry by key.
    /// </summary>
    /// <param name="key">Configuration key.</param>
    /// <param name="body">Configuration payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated configuration DTO.</returns>
    [HttpPut("{key}")]
    [RequirePermission(PlatformPermissions.ConfigManage)]
    public async Task<IActionResult> Upsert(
        [FromRoute] string key,
        [FromBody] UpsertSystemConfigBody body,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new UpsertSystemConfigCommand(
                key,
                body.Value,
                body.Group,
                body.Description,
                body.IsPublic,
                body.ExpectedVersion),
            cancellationToken);

        return FromResult(result);
    }

    /// <summary>
    /// Soft-deletes a system configuration entry by key.
    /// </summary>
    /// <param name="key">Configuration key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpDelete("{key}")]
    [RequirePermission(PlatformPermissions.ConfigManage)]
    public async Task<IActionResult> Delete([FromRoute] string key, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new DeleteSystemConfigCommand(key), cancellationToken));
}
