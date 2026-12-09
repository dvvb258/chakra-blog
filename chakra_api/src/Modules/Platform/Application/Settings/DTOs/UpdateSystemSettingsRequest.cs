using System.Text.Json;

namespace Platform.Application.Settings.DTOs;

/// <summary>
/// 更新系统设置请求体（config 为对默认配置的覆盖项，仅需提交需要覆盖的字段）
/// </summary>
public sealed record UpdateSystemSettingsRequest
{
    /// <summary>
    /// 配置覆盖项 JSON 对象
    /// </summary>
    public JsonElement? Config { get; init; }
}
