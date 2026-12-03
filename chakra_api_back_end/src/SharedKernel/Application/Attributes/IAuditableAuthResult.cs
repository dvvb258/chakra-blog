namespace SharedKernel.Application.Attributes;

/// <summary>
/// 由认证响应 DTO 显式实现，用于在不跨模块耦合的情况下为登录审计日志补充实际登录用户标识
/// </summary>
public interface IAuditableAuthResult
{
    /// <summary>
    /// 认证成功的用户 ID
    /// </summary>
    long AuditUserId { get; }

    /// <summary>
    /// 认证成功的用户名
    /// </summary>
    string? AuditUsername { get; }
}
