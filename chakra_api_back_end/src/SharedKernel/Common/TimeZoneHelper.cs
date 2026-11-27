namespace SharedKernel.Common;

/// <summary>
/// 跨平台时区辅助工具（默认中国标准时间，支持跨平台无缝解析）
/// </summary>
public static class TimeZoneHelper
{
    private static readonly Lazy<TimeZoneInfo> DefaultZoneLazy = new(() =>
        TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "China Standard Time" : "Asia/Shanghai"));

    /// <summary>
    /// 获取应用配置的时区信息（跨平台安全）
    /// </summary>
    public static TimeZoneInfo AppTimeZone => DefaultZoneLazy.Value;

    /// <summary>
    /// PostgreSQL 数据库统一支持的 IANA 时区标识名
    /// </summary>
    public const string DbTimeZone = "Asia/Shanghai";

    /// <summary>
    /// 将 UTC 时间转换为应用本地业务时间
    /// </summary>
    /// <param name="utcDateTime">UTC 时间</param>
    /// <returns>应用本地时间</returns>
    public static DateTime ConvertToLocalTime(DateTime utcDateTime)
    {
        var utc = utcDateTime.Kind == DateTimeKind.Local
            ? utcDateTime.ToUniversalTime()
            : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);

        return TimeZoneInfo.ConvertTimeFromUtc(utc, AppTimeZone);
    }

    /// <summary>
    /// 将外部传入的 DateTime（Utc / Local / Unspecified）规范化为 DateTimeKind.Utc，避免 Npgsql 写入 timestamptz 参数时抛 ArgumentException
    /// </summary>
    /// <param name="dateTime">原始时间（Unspecified 按应用业务基准时区视为北京时间）</param>
    /// <returns>Utc 时间</returns>
    public static DateTime NormalizeToUtc(DateTime dateTime) => dateTime.Kind switch
    {
        DateTimeKind.Utc => dateTime,
        DateTimeKind.Local => dateTime.ToUniversalTime(),
        _ => TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified),
            AppTimeZone),
    };

    /// <summary>
    /// 将可空 DateTime 规范化为 DateTimeKind.Utc
    /// </summary>
    /// <param name="dateTime">可空原始时间</param>
    /// <returns>可空 Utc 时间</returns>
    public static DateTime? NormalizeToUtc(DateTime? dateTime) =>
        dateTime.HasValue ? NormalizeToUtc(dateTime.Value) : null;
}
