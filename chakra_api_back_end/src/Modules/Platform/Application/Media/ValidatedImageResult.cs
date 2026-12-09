namespace Platform.Application.Media;

/// <summary>
/// 通过魔数与白名单校验后的安全图片元数据
/// </summary>
/// <param name="CanonicalContentType">服务端推导的规范图片 MIME 类型</param>
/// <param name="CanonicalExtension">规范扩展名</param>
public sealed record ValidatedImageResult(string CanonicalContentType, string CanonicalExtension);
