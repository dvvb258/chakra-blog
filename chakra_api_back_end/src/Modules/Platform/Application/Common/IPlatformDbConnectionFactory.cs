using SharedKernel.Infrastructure;

namespace Platform.Application.Common;

/// <summary>
/// Platform 模块 Dapper 连接工厂接口（供应用层只读查询使用）
/// </summary>
public interface IPlatformDbConnectionFactory : IDbConnectionFactory
{
}
