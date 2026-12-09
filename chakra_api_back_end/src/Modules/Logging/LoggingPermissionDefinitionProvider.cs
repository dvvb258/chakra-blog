using SharedKernel.Constants;
using SharedKernel.Modularity;

namespace Logging;

/// <summary>
/// Logging 模块权限定义提供器
/// </summary>
public sealed class LoggingPermissionDefinitionProvider : IPermissionDefinitionProvider
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionMetadata> GetPermissions() =>
    [
        new(LoggingPermissions.LogAuditView, "审计日志", "系统日志", "分页多维筛选查询业务操作审计日志"),
        new(LoggingPermissions.LogExceptionView, "异常日志", "系统日志", "查询系统未处理异常日志及完整堆栈追踪"),
    ];
}
