namespace SharedKernel.Application.Attributes;

/// <summary>
/// 由登录命令显式实现，用于在认证失败时记录尝试登录的账号名（禁止暴露密码等敏感凭据）
/// </summary>
public interface IAuditableAccountRequest
{
    /// <summary>
    /// 尝试登录的账号名称或邮箱
    /// </summary>
    string? AuditAccount { get; }
}
