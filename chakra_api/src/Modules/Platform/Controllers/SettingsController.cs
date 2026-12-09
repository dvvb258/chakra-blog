using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Platform.Application.Settings.Queries;
using SharedKernel.Api;
using SharedKernel.Application;

namespace Platform.Controllers;

/// <summary>
/// 系统公开设置控制器（公开只读，供前端初始化读取）
/// </summary>
[AllowAnonymous]
[Route("api/settings")]
public class SettingsController : BaseApiController
{
    private readonly IMediator _mediator;

    public SettingsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    /// <summary>
    /// 获取系统设置覆盖项（无配置时返回空对象）
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>配置覆盖项 JSON</returns>
    [HttpGet("system")]
    [ProducesResponseType(typeof(ApiResult<JsonElement>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetSystemSettingsQuery(), cancellationToken);
        return Success(result);
    }
}
