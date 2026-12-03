using System.Buffers.Binary;
using SharedKernel.Application.Exceptions;

namespace Content.Application.Media;

/// <summary>
/// 管理端图片上传安全校验器（校验扩展名、请求 MIME 类型与文件魔数一致性，返回服务端可信 ContentType）
/// </summary>
public static class ImageUploadValidator
{
    private sealed record ImageFormatRule(
        string CanonicalContentType,
        string CanonicalExtension,
        HashSet<string> AllowedExtensions,
        HashSet<string> AllowedDeclaredContentTypes);

    private static readonly ImageFormatRule JpegRule = new(
        "image/jpeg",
        ".jpg",
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg" },
        new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/jpg", "image/pjpeg" });

    private static readonly ImageFormatRule PngRule = new(
        "image/png",
        ".png",
        new(StringComparer.OrdinalIgnoreCase) { ".png" },
        new(StringComparer.OrdinalIgnoreCase) { "image/png" });

    private static readonly ImageFormatRule GifRule = new(
        "image/gif",
        ".gif",
        new(StringComparer.OrdinalIgnoreCase) { ".gif" },
        new(StringComparer.OrdinalIgnoreCase) { "image/gif" });

    private static readonly ImageFormatRule WebpRule = new(
        "image/webp",
        ".webp",
        new(StringComparer.OrdinalIgnoreCase) { ".webp" },
        new(StringComparer.OrdinalIgnoreCase) { "image/webp" });

    private static readonly ImageFormatRule BmpRule = new(
        "image/bmp",
        ".bmp",
        new(StringComparer.OrdinalIgnoreCase) { ".bmp" },
        new(StringComparer.OrdinalIgnoreCase) { "image/bmp", "image/x-ms-bmp", "image/x-bmp" });

    private static readonly HashSet<string> AllAllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    private static readonly HashSet<int> ValidBmpDibHeaderSizes = [12, 40, 52, 56, 64, 108, 124];

    /// <summary>
    /// 校验上传的图片流、文件名与声明 MIME 类型，返回不可伪造的服务端规范 MIME 与扩展名
    /// </summary>
    /// <param name="stream">上传文件二进制流</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="declaredContentType">请求携带的 ContentType</param>
    /// <returns>经过严格核验的图片规范元数据</returns>
    public static ValidatedImageResult ValidateAndDetect(Stream stream, string fileName, string? declaredContentType)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllAllowedExtensions.Contains(ext))
        {
            throw new BusinessException($"仅支持上传图片类型文件（{string.Join(", ", AllAllowedExtensions)}）", 400);
        }

        var normalizedDeclaredMime = NormalizeMediaType(declaredContentType);
        if (!string.IsNullOrEmpty(normalizedDeclaredMime) &&
            !string.Equals(normalizedDeclaredMime, "application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
            !IsAllowedDeclaredMime(normalizedDeclaredMime))
        {
            throw new BusinessException("不支持的文件 MIME 类型，仅允许上传合法静态/动图图片", 400);
        }

        var rule = DetectRuleFromMagicHeader(stream)
            ?? throw new BusinessException("文件头校验失败，上传文件非有效合法图片", 400);

        if (!rule.AllowedExtensions.Contains(ext))
        {
            throw new BusinessException("文件扩展名与实际图片格式不匹配", 400);
        }

        if (!string.IsNullOrEmpty(normalizedDeclaredMime) &&
            !string.Equals(normalizedDeclaredMime, "application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
            !rule.AllowedDeclaredContentTypes.Contains(normalizedDeclaredMime))
        {
            throw new BusinessException("请求 Content-Type 与实际图片格式不匹配", 400);
        }

        return new ValidatedImageResult(rule.CanonicalContentType, ext.ToLowerInvariant());
    }

    private static string? NormalizeMediaType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return null;
        }

        var semiIndex = contentType.IndexOf(';');
        var raw = semiIndex >= 0 ? contentType[..semiIndex] : contentType;
        return raw.Trim();
    }

    private static bool IsAllowedDeclaredMime(string mime) =>
        JpegRule.AllowedDeclaredContentTypes.Contains(mime) ||
        PngRule.AllowedDeclaredContentTypes.Contains(mime) ||
        GifRule.AllowedDeclaredContentTypes.Contains(mime) ||
        WebpRule.AllowedDeclaredContentTypes.Contains(mime) ||
        BmpRule.AllowedDeclaredContentTypes.Contains(mime);

    private static ImageFormatRule? DetectRuleFromMagicHeader(Stream stream)
    {
        if (stream.CanSeek && stream.Length < 12)
        {
            return null;
        }

        Span<byte> header = stackalloc byte[26];
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            var bytesRead = stream.ReadAtLeast(header, 12, throwOnEndOfStream: false);
            if (bytesRead < 12)
            {
                return null;
            }

            // JPEG (FF D8 FF)
            if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                return JpegRule;
            }

            // PNG (89 50 4E 47 0D 0A 1A 0A)
            if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            {
                return PngRule;
            }

            // GIF (GIF87a / GIF89a)
            if (header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38 &&
                (header[4] == 0x37 || header[4] == 0x39) && header[5] == 0x61)
            {
                return GifRule;
            }

            // WebP (RIFF....WEBP)
            if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
            {
                return WebpRule;
            }

            // BMP (BM + 完整文件头 + 合法 DIB 头长度，防止仅前两字节为 BM 的脚本伪造文件绕过)
            if (header[0] == 0x42 && header[1] == 0x4D && bytesRead >= 26)
            {
                var dibHeaderSize = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(14, 4));
                if (ValidBmpDibHeaderSizes.Contains(dibHeaderSize))
                {
                    return BmpRule;
                }
            }

            return null;
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }
}
