namespace ApiHost.DTOs;

/// <summary>
/// 系统基本元数据
/// </summary>
public sealed record SystemInfoDto
{
    /// <summary>
    /// 系统名称
    /// </summary>
    public string SystemName { get; init; } = "ChakraCore";

    /// <summary>
    /// 当前后端系统架构版本号
    /// </summary>
    public string Version { get; init; } = "1.0.0";
}
