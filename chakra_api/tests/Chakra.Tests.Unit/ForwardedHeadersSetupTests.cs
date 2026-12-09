using System.Net;
using Chakra.BuildingBlocks.Web.Extensions;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Chakra.Tests.Unit;

public class ForwardedHeadersSetupTests
{
    private static ForwardedHeadersMiddleware CreateMiddleware(IConfiguration configuration, RequestDelegate? terminal = null)
    {
        var options = new ForwardedHeadersOptions();
        ForwardedHeadersSetup.Configure(options, configuration);
        return new ForwardedHeadersMiddleware(
            terminal ?? (_ => Task.CompletedTask),
            NullLoggerFactory.Instance,
            Options.Create(options));
    }

    [Theory]
    [InlineData("172.18.0.3")]
    [InlineData("::ffff:172.18.0.3")]
    [InlineData("10.0.1.5")]
    [InlineData("192.168.1.20")]
    public async Task TrustedPrivateProxy_ShouldForwardClientIpAndHttpsProto(string proxyIp)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var middleware = CreateMiddleware(config);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(proxyIp);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.5";
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        await middleware.Invoke(context);

        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.5"));
        context.Request.IsHttps.Should().BeTrue();
    }

    [Fact]
    public async Task SpoofedLeftmostXForwardedFor_ShouldNotBypassRateLimitIp()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var middleware = CreateMiddleware(config);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.3");
        context.Request.Headers["X-Forwarded-For"] = "1.2.3.4, 203.0.113.5";

        await middleware.Invoke(context);

        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.5"));
    }

    [Fact]
    public async Task UntrustedPublicPeer_ShouldIgnoreForwardedHeaders()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var middleware = CreateMiddleware(config);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.10");
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = "1.2.3.4";
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        await middleware.Invoke(context);

        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("198.51.100.10"));
        context.Request.IsHttps.Should().BeFalse();
    }

    [Fact]
    public async Task TrustPrivateNetworksDisabled_ShouldIgnorePrivateProxyUnlessExplicitlyConfigured()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ReverseProxy:TrustPrivateNetworks"] = "false",
            })
            .Build();
        var middleware = CreateMiddleware(config);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.3");
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.5";

        await middleware.Invoke(context);

        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("172.18.0.3"));
    }
}
