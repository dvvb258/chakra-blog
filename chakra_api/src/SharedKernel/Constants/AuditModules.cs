namespace SharedKernel.Constants;

/// <summary>
/// 系统审计日志兜底模块常量（各业务模块应在模块内部定义各自的模块名常量）
/// </summary>
public static class AuditModules
{
    /// <summary>
    /// 未显式声明 [AuditLog] 时的兜底模块
    /// </summary>
    public const string System = "系统业务";
}
