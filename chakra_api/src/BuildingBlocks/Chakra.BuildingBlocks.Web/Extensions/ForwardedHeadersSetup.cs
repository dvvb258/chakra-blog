using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace Chakra.BuildingBlocks.Web.Extensions;

/// <summary>
/// Configures reverse-proxy forwarded headers (<c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c>).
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

        // Trust RFC 1918 private ranges and IPv6 ULA by default for Docker/local reverse proxies.
        var trustPrivateNetworks = configuration.GetValue<bool?>("ReverseProxy:TrustPrivateNetworks") ?? true;
        if (trustPrivateNetworks)
        {
            foreach (var cidr in DefaultPrivateCidrs)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
            }
        }

        foreach (var address in configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
        {
            options.KnownProxies.Add(IPAddress.Parse(address.Trim()));
        }

        foreach (var network in configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network.Trim()));
        }
    }
}
