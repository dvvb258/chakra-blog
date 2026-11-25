using Content.Application.Media;
using Content.Controllers;
using FluentAssertions;
using SharedKernel.Application.Attributes;
using SharedKernel.Application.Exceptions;
using SharedKernel.Constants;
using Xunit;

namespace Chakra.Tests.Unit;

public class AdminMediaSecurityTests
{
    private static readonly byte[] PngSample =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
    ];

    private static readonly byte[] JpegSample =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46,
        0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01,
    ];

    private static byte[] CreateValidBmpHeader()
    {
        var bytes = new byte[30];
        bytes[0] = 0x42; // B
        bytes[1] = 0x4D; // M
        bytes[14] = 40;  // BITMAPINFOHEADER = 40 bytes (LE)
        return bytes;
    }

    [Fact]
    public void AdminMediaController_ShouldRequireWriteOrSettingsPermission()
    {
        var attrs = typeof(AdminMediaController)
            .GetCustomAttributes(typeof(RequirePermissionAttribute), inherit: true)
            .Cast<RequirePermissionAttribute>()
            .ToArray();

        attrs.Should().NotBeEmpty();
        var permissions = attrs.SelectMany(a => a.Permissions).ToArray();
        permissions.Should().Contain(Permissions.ArticleCreate);
        permissions.Should().Contain(Permissions.ArticleEdit);
        permissions.Should().Contain(Permissions.SettingsManage);
    }

    [Fact]
    public void ValidateAndDetect_ValidPngWithOctetStream_ShouldReturnCanonicalPngMime()
    {
        using var ms = new MemoryStream(PngSample);

        var result = ImageUploadValidator.ValidateAndDetect(ms, "dir/../avatar.PNG", "application/octet-stream");

        result.CanonicalContentType.Should().Be("image/png");
        result.CanonicalExtension.Should().Be(".png");
        ms.Position.Should().Be(0);
    }

    [Fact]
    public void ValidateAndDetect_ValidBmp_ShouldReturnCanonicalBmpMime()
    {
        using var ms = new MemoryStream(CreateValidBmpHeader());

        var result = ImageUploadValidator.ValidateAndDetect(ms, "image.bmp", "image/x-ms-bmp");

        result.CanonicalContentType.Should().Be("image/bmp");
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("image/svg+xml")]
    [InlineData("application/javascript")]
    public void ValidateAndDetect_DangerousDeclaredContentType_ShouldThrowBusinessException(string badMime)
    {
        using var ms = new MemoryStream(PngSample);

        var act = () => ImageUploadValidator.ValidateAndDetect(ms, "cover.png", badMime);

        act.Should().Throw<BusinessException>();
    }

    [Fact]
    public void ValidateAndDetect_FakeBmpScriptPayload_ShouldBeRejected()
    {
        var payload = "BM<script>alert(1)</script>padding"u8.ToArray();
        using var ms = new MemoryStream(payload);

        var act = () => ImageUploadValidator.ValidateAndDetect(ms, "xss.bmp", "image/bmp");

        act.Should().Throw<BusinessException>();
    }

    [Fact]
    public void ValidateAndDetect_MismatchedExtensionAndMagic_ShouldBeRejected()
    {
        using var ms = new MemoryStream(JpegSample);

        var act = () => ImageUploadValidator.ValidateAndDetect(ms, "photo.png", "image/png");

        act.Should().Throw<BusinessException>();
    }

    [Fact]
    public void ValidateAndDetect_SvgExtension_ShouldBeRejected()
    {
        using var ms = new MemoryStream("<svg xmlns='http://www.w3.org/2000/svg'></svg>"u8.ToArray());

        var act = () => ImageUploadValidator.ValidateAndDetect(ms, "icon.svg", "image/svg+xml");

        act.Should().Throw<BusinessException>();
    }
}
