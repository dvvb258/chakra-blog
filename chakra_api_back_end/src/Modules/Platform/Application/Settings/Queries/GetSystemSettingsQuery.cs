using System.Text.Json;
using SharedKernel.Application.CQRS;

namespace Platform.Application.Settings.Queries;

/// <summary>
/// 获取系统设置覆盖项查询
/// </summary>
public sealed record GetSystemSettingsQuery : IQuery<JsonElement>;
