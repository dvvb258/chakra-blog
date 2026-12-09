using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ApiHost.Infrastructure;

/// <summary>
/// Configures reverse-proxy forwarded headers (X-Forwarded-For and X-Forwarded-Proto).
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
    /// Configures trusted proxy networks and forwarding limits for reverse-proxy and container deployments.
    /// </summary>
    /// <param name="options">Forwarded headers options.</param>
    /// <param name="configuration">Application configuration.</param>
    public static void Configure(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configuration);

        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

        var forwardLimit = configuration.GetValue<int?>("ReverseProxy:ForwardLimit");
        options.ForwardLimit = forwardLimit is > 0 ? forwardLimit.Value : 2;

        // Trust RFC 1918 private ranges and IPv6 ULA by default for local/Docker bridge proxies.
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
