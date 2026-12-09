using SharedKernel.Application.Attributes;
using SharedKernel.Application.CQRS;

namespace Platform.Application.Settings.Commands;

/// <summary>
/// 更新系统设置命令
/// </summary>
/// <param name="ConfigJson">配置覆盖项 JSON</param>
[AuditLog(PlatformAuditModules.Settings, "更新系统设置")]
public sealed record UpdateSystemSettingsCommand(string ConfigJson) : ICommand;
