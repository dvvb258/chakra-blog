namespace Logging;

/// <summary>
/// Logging 模块权限代号常量
/// </summary>
public static class LoggingPermissions
{
    /// <summary>查看业务操作审计日志</summary>
    public const string LogAuditView = "system:log:audit:view";

    /// <summary>查看系统未处理异常日志</summary>
    public const string LogExceptionView = "system:log:exception:view";
}
