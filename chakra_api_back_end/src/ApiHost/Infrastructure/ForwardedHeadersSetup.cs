using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ApiHost.Infrastructure;

/// <summary>
/// 反向代理转发头（X-Forwarded-For / X-Forwarded-Proto）配置辅助器
/// </summary>
public static class ForwardedHeadersSetup
{
    private static readonly string[] DefaultPrivateCidrs =
    [
        "10.0.0.0/8",
        "172.16.0.0/12",
        "192.168.0.0/16",
        "fc00::/7",
    ];

    /// <summary>
    /// 配置受信任的反向代理网段与转发深度，保障容器部署与前置代理下的真实客户端 IP 与 HTTPS 状态识别
    /// </summary>
    /// <param name="options">转发头配置项</param>
    /// <param name="configuration">应用配置</param>
    public static void Configure(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configuration);

        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

        var forwardLimit = configuration.GetValue<int?>("ReverseProxy:ForwardLimit");
        options.ForwardLimit = forwardLimit is > 0 ? forwardLimit.Value : 2;

        // 默认自动信任 RFC 1918 私有网段与 IPv6 ULA，兼容 Docker Compose 容器桥接（chakra-admin / chakra-blog）与本机反代；
        // 若部署在特殊代理网络下或需仅允许特定反代主机，可通过 ReverseProxy:KnownProxies / KnownNetworks 显式追加，或将 TrustPrivateNetworks 设为 false。
        var trustPrivateNetworks = configuration.GetValue<bool?>("ReverseProxy:TrustPrivateNetworks") ?? true;
        if (trustPrivateNetworks)
        {
            foreach (var cidr in DefaultPrivateCidrs)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
            }
        }

        foreach (var address in ParseConfiguredValues(configuration, "ReverseProxy:KnownProxies"))
        {
            options.KnownProxies.Add(IPAddress.Parse(address));
        }

        foreach (var network in ParseConfiguredValues(configuration, "ReverseProxy:KnownNetworks"))
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
    }

    private static IEnumerable<string> ParseConfiguredValues(IConfiguration configuration, string sectionKey)
    {
        var section = configuration.GetSection(sectionKey);
        var items = section.Get<string[]>();
        if (items is { Length: > 0 })
        {
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    yield return item.Trim();
                }
            }

            yield break;
        }

        // 兼容环境变量传入逗号分隔的代理 IP / 网段列表
        var raw = section.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            yield break;
        }

        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return part;
        }
    }
}
