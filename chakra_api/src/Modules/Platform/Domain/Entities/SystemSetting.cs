using SharedKernel.Domain;

namespace Platform.Domain.Entities;

/// <summary>
/// 系统设置实体（全站单行 JSON 配置，保存对系统默认配置的覆盖项）
/// </summary>
public class SystemSetting : Entity, IAggregateRoot
{
    /// <summary>
    /// 单例行主键（全系统仅一条记录）
    /// </summary>
    public const long SingletonId = 1;

    /// <summary>
    /// 配置覆盖项 JSON（仅保存需要覆盖默认值的字段）
    /// </summary>
    public string ConfigJson { get; private set; } = "{}";

    private SystemSetting()
        : base()
    {
    }

    /// <summary>
    /// 创建系统设置
    /// </summary>
    /// <param name="configJson">配置覆盖项 JSON</param>
    public SystemSetting(string configJson)
        : base(SingletonId)
    {
        Update(configJson);
    }

    /// <summary>
    /// 更新配置覆盖项
    /// </summary>
    /// <param name="configJson">配置覆盖项 JSON</param>
    public void Update(string configJson)
    {
        ConfigJson = string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson.Trim();
        SetUpdatedAt();
    }
}
