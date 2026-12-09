using System.Net.Mail;

namespace Chakra.BuildingBlocks.Core.Common;

/// <summary>
/// Validation helpers for HTTP(S) URLs, safe relative paths, and email addresses.
/// </summary>
public static class UrlSafety
{
    /// <summary>
    /// Validates whether a string is a well-formed absolute <c>http://</c> or <c>https://</c> URL.
    /// </summary>
    /// <param name="value">Input URL string.</param>
    /// <returns><c>true</c> if valid HTTP(S) URL; otherwise <c>false</c>.</returns>
    public static bool IsHttpOrHttpsUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (ContainsUnsafeControlOrWhitespace(trimmed))
        {
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
               && !string.IsNullOrWhiteSpace(uri.Host);
    }

    /// <summary>
    /// Validates whether a string is a safe single-slash relative path (rejecting protocol-relative <c>//</c>) or HTTP(S) URL.
    /// </summary>
    /// <param name="value">Input path or URL.</param>
    /// <returns><c>true</c> if safe to store and render; otherwise <c>false</c>.</returns>
    public static bool IsSafeHttpOrRelativePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (ContainsUnsafeControlOrWhitespace(trimmed) || trimmed.Contains('\\'))
        {
            return false;
        }

        if (trimmed.StartsWith('/'))
        {
            return !trimmed.StartsWith("//", StringComparison.Ordinal);
        }

        return IsHttpOrHttpsUrl(trimmed);
    }

    /// <summary>
    /// Validates an email address while rejecting dangerous scheme prefixes and control characters.
    /// </summary>
    /// <param name="value">Input email string.</param>
    /// <returns><c>true</c> if valid and safe; otherwise <c>false</c>.</returns>
    public static bool IsSafeEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > 254 || ContainsUnsafeControlOrWhitespace(trimmed))
        {
            return false;
        }

        if (trimmed.Contains(':') || trimmed.Contains('<') || trimmed.Contains('>'))
        {
            return false;
        }

        return MailAddress.TryCreate(trimmed, out var parsed)
               && string.Equals(parsed.Address, trimmed, StringComparison.Ordinal);
    }

    private static bool ContainsUnsafeControlOrWhitespace(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                return true;
            }
        }

        return false;
    }
}
