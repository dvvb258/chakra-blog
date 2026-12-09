using System.Buffers.Binary;
using SharedKernel.Application.Exceptions;

namespace Platform.Application.Media;

/// <summary>
/// Validates uploaded image streams against allowed extensions, declared MIME types, and binary magic headers.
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
    /// Validates the stream, file extension, and declared MIME type, returning server-trusted canonical metadata.
    /// </summary>
    /// <param name="stream">Uploaded file stream.</param>
    /// <param name="fileName">Original file name.</param>
    /// <param name="declaredContentType">Client-declared Content-Type header.</param>
    /// <returns>Server-verified <see cref="ValidatedImageResult"/>.</returns>
    public static ValidatedImageResult ValidateAndDetect(Stream stream, string fileName, string? declaredContentType)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllAllowedExtensions.Contains(ext))
        {
            throw new BusinessException(
                $"Only image files are supported ({string.Join(", ", AllAllowedExtensions)}).",
                400,
                "PLATFORM.UNSUPPORTED_FILE_EXTENSION");
        }

        var normalizedDeclaredMime = NormalizeMediaType(declaredContentType);
        if (!string.IsNullOrEmpty(normalizedDeclaredMime) &&
            !string.Equals(normalizedDeclaredMime, "application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
            !IsAllowedDeclaredMime(normalizedDeclaredMime))
        {
            throw new BusinessException(
                "Unsupported file MIME type. Only valid image uploads are allowed.",
                400,
                "PLATFORM.UNSUPPORTED_MIME_TYPE");
        }

        var rule = DetectRuleFromMagicHeader(stream)
            ?? throw new BusinessException(
                "Invalid file signature. The uploaded file is not a valid image.",
                400,
                "PLATFORM.INVALID_FILE_SIGNATURE");

        if (!rule.AllowedExtensions.Contains(ext))
        {
            throw new BusinessException(
                "File extension does not match the detected image format.",
                400,
                "PLATFORM.EXTENSION_MISMATCH");
        }

        if (!string.IsNullOrEmpty(normalizedDeclaredMime) &&
            !string.Equals(normalizedDeclaredMime, "application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
            !rule.AllowedDeclaredContentTypes.Contains(normalizedDeclaredMime))
        {
            throw new BusinessException(
                "Declared Content-Type does not match the detected image format.",
                400,
                "PLATFORM.MIME_MISMATCH");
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

            if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                return JpegRule;
            }

            if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            {
                return PngRule;
            }

            if (header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38 &&
                (header[4] == 0x37 || header[4] == 0x39) && header[5] == 0x61)
            {
                return GifRule;
            }

            if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
            {
                return WebpRule;
            }

            // Require valid DIB header length to reject spoofed "BM..." script payloads.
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
