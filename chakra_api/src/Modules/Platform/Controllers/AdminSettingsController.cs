using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Platform.Application.Settings.Commands;
using Platform.Application.Settings.DTOs;
using Platform.Application.Settings.Queries;
using SharedKernel.Api;
using SharedKernel.Application;
using SharedKernel.Application.Attributes;

namespace Platform.Controllers;

/// <summary>
/// 管理端系统设置控制器（需系统设置管理权限）
/// </summary>
[Authorize]
[Route("api/admin/settings")]
public class AdminSettingsController : BaseApiController
{
    private readonly IMediator _mediator;

    public AdminSettingsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    /// <summary>
    /// 获取当前系统设置覆盖项（管理端编辑用）
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>配置覆盖项 JSON</returns>
    [HttpGet("system")]
    [RequirePermission(PlatformPermissions.SettingsManage)]
    [ProducesResponseType(typeof(ApiResult<JsonElement>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetSystemSettingsQuery(), cancellationToken);
        return Success(result);
    }

    /// <summary>
    /// 保存系统设置覆盖项（整体覆盖，未提交的字段回落代码默认值）
    /// </summary>
    /// <param name="request">配置覆盖项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作状态</returns>
    [HttpPut("system")]
    [RequirePermission(PlatformPermissions.SettingsManage)]
    [ProducesResponseType(typeof(ApiResult<string>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAsync([FromBody] UpdateSystemSettingsRequest request, CancellationToken cancellationToken)
    {
        var rawJson = request.Config?.GetRawText() ?? "null";
        await _mediator.Send(new UpdateSystemSettingsCommand(rawJson), cancellationToken);
        return Success("系统设置已保存");
    }
}
