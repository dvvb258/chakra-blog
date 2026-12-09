using SharedKernel.Constants;

namespace SharedKernel.Modularity;

/// <summary>
/// 模块权限定义提供器：各模块实现此接口声明自身暴露的权限元数据，供 RBAC 授权管理聚合展示
/// </summary>
public interface IPermissionDefinitionProvider
{
    /// <summary>
    /// 获取当前模块声明的全部权限元数据集合
    /// </summary>
    /// <returns>权限元数据只读集合</returns>
    IReadOnlyList<PermissionMetadata> GetPermissions();
}
