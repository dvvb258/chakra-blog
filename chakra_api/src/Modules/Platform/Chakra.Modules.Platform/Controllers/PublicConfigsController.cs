using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.Platform.Application.Configs;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Chakra.Modules.Platform.Controllers;

/// <summary>
/// Public platform configuration bootstrap endpoints.
/// </summary>
[Route("api/platform/configs")]
public sealed class PublicConfigsController(ISender sender) : BaseApiController
{
    /// <summary>
    /// Returns public platform configurations for client bootstrap.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary of public key-value entries.</returns>
    [HttpGet("public")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublic(CancellationToken cancellationToken)
        => FromResult(await sender.Send(new GetPublicConfigsQuery(), cancellationToken));
}
