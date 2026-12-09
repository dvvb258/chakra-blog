using System.Net;
using FluentAssertions;
using SharedKernel.Common;
using Xunit;

namespace ChakraCore.Tests.Unit;

public class UrlSafetyTests
{
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.8.1", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fc00::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2606:4700:4700::1111", false)]
    public void IsPrivateOrReservedIpAddress_ShouldDetectInternalRanges(string ip, bool expectedPrivate)
    {
        UrlSafety.IsPrivateOrReservedIpAddress(IPAddress.Parse(ip)).Should().Be(expectedPrivate);
    }

    [Theory]
    [InlineData("http://127.0.0.1/feed", false)]
    [InlineData("http://localhost:8080/api", false)]
    [InlineData("http://169.254.169.254/latest/meta-data/", false)]
    [InlineData("http://metadata.internal/token", false)]
    [InlineData("ftp://example.com/file", false)]
    [InlineData("https://example.com/feed", true)]
    public void TryValidatePublicHttpUrl_ShouldBlockInternalAndInvalidUrls(string rawUrl, bool expectedValid)
    {
        UrlSafety.TryValidatePublicHttpUrl(rawUrl, out _).Should().Be(expectedValid);
    }

    [Theory]
    [InlineData("/uploads/2026/12/a.png", true)]
    [InlineData("https://cdn.example.com/a.png", true)]
    [InlineData("//evil.example.com/a.png", false)]
    [InlineData("javascript:alert(1)", false)]
    public void IsSafeHttpOrRelativePath_ShouldRejectUnsafePaths(string path, bool expectedSafe)
    {
        UrlSafety.IsSafeHttpOrRelativePath(path).Should().Be(expectedSafe);
    }

    [Theory]
    [InlineData("admin@example.com", true)]
    [InlineData("mailto:evil@example.com", false)]
    [InlineData("bad<user>@example.com", false)]
    public void IsSafeEmail_ShouldRejectUnsafeSchemes(string email, bool expectedSafe)
    {
        UrlSafety.IsSafeEmail(email).Should().Be(expectedSafe);
    }
}
