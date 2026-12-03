using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using SharedKernel.Application.Exceptions;

namespace Content.Application.Stats;

/// <summary>
/// 统计接口匿名访客标识解析与防刷配额工具
/// </summary>
internal static class VisitorIdentity
{
    private const int MaxVisitorTokenLength = 64;
    private static readonly TimeSpan PerIpQuotaWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// 将客户端 IP 与经过合法性校验的前端访客标识绑定为匿名哈希（防止跨 IP 冒用与畸形头注入）
    /// </summary>
    /// <param name="visitorId">前端持久化访客标识</param>
    /// <param name="clientIp">客户端 IP 地址</param>
    /// <returns>可用于去重与存储的匿名标识</returns>
    public static string Resolve(string? visitorId, string? clientIp)
    {
        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();
        var normalizedVisitor = NormalizeVisitorToken(visitorId);

        string source;
        if (normalizedIp is not null && normalizedVisitor is not null)
        {
            source = $"{normalizedIp}|{normalizedVisitor}";
        }
        else if (normalizedIp is not null)
        {
            source = normalizedIp;
        }
        else if (normalizedVisitor is not null)
        {
            source = normalizedVisitor;
        }
        else
        {
            throw new BusinessException("无法识别访客身份，请刷新页面后重试", 400);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
    }

    /// <summary>
    /// 限制同一 IP 在统计窗口内针对单篇文章伪造大量不同 X-Visitor-Id 进行刷量
    /// </summary>
    /// <param name="cache">内存缓存实例</param>
    /// <param name="actionScope">统计动作作用域（如 view/like）</param>
    /// <param name="articleId">文章 ID</param>
    /// <param name="clientIp">客户端 IP</param>
    /// <param name="visitorKey">已绑定的访客哈希键</param>
    /// <param name="maxDistinctPerIp">单 IP 单文章窗口内允许的不同访客上限</param>
    /// <returns>若仍在配额内返回 true，否则返回 false</returns>
    public static bool TryAcquirePerIpVisitorSlot(
        IMemoryCache? cache,
        string actionScope,
        long articleId,
        string? clientIp,
        string visitorKey,
        int maxDistinctPerIp = 10)
    {
        if (cache is null || string.IsNullOrWhiteSpace(clientIp))
        {
            return true;
        }

        var quotaKey = $"stats_ip_quota:{actionScope}:{articleId}:{clientIp.Trim()}";
        var seenVisitors = cache.GetOrCreate(quotaKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = PerIpQuotaWindow;
            return new HashSet<string>(StringComparer.Ordinal);
        })!;

        lock (seenVisitors)
        {
            if (seenVisitors.Contains(visitorKey))
            {
                return true;
            }

            if (seenVisitors.Count >= maxDistinctPerIp)
            {
                return false;
            }

            seenVisitors.Add(visitorKey);
            return true;
        }
    }

    private static string? NormalizeVisitorToken(string? visitorId)
    {
        if (string.IsNullOrWhiteSpace(visitorId))
        {
            return null;
        }

        var trimmed = visitorId.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxVisitorTokenLength)
        {
            return null;
        }

        foreach (var ch in trimmed)
        {
            var isSafe = char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-';
            if (!isSafe)
            {
                return null;
            }
        }

        return trimmed;
    }
}
