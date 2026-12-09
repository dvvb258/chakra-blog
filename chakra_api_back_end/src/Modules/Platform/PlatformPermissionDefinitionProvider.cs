using SharedKernel.Constants;
using SharedKernel.Modularity;

namespace Platform;

/// <summary>
/// Platform 模块权限定义提供器
/// </summary>
public sealed class PlatformPermissionDefinitionProvider : IPermissionDefinitionProvider
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionMetadata> GetPermissions() =>
    [
        new(PlatformPermissions.SettingsManage, "系统设置", "系统管理", "维护系统基础参数、品牌信息与运行配置"),
        new(PlatformPermissions.MediaUpload, "上传媒体", "系统管理", "上传图片与静态文件至本地或对象存储"),
    ];
}
