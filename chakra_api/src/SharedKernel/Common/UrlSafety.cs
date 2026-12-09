using System.Net;
using System.Net.Mail;
using System.Net.Sockets;

namespace SharedKernel.Common;

/// <summary>
/// Validation helpers for URLs, relative paths, email addresses, and outbound SSRF targets.
/// </summary>
public static class UrlSafety
{
    private static readonly string[] BlockedHostSuffixes =
    [
        ".local",
        ".internal",
        ".localhost",
        ".localdomain",
    ];

    /// <summary>
    /// Validates whether a string is a well-formed absolute http:// or https:// URL.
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
    /// Validates whether a string is a safe single-slash relative path (rejecting protocol-relative //) or HTTP(S) URL.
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

    /// <summary>
    /// Validates an outbound HTTP(S) target URL while blocking loopback, private, and internal hostnames.
    /// </summary>
    /// <param name="rawUrl">Raw target URL.</param>
    /// <param name="uri">Parsed URI when valid.</param>
    /// <returns><c>true</c> if the target is a public HTTP(S) endpoint; otherwise <c>false</c>.</returns>
    public static bool TryValidatePublicHttpUrl(string? rawUrl, out Uri? uri)
    {
        uri = null;
        if (!IsHttpOrHttpsUrl(rawUrl))
        {
            return false;
        }

        if (!Uri.TryCreate(rawUrl!.Trim(), UriKind.Absolute, out var parsed))
        {
            return false;
        }

        var host = parsed.DnsSafeHost.Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || BlockedHostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (IPAddress.TryParse(host, out var ip) && IsPrivateOrReservedIpAddress(ip))
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>
    /// Checks whether an IP address belongs to loopback, private, link-local, or reserved ranges.
    /// </summary>
    /// <param name="address">Target IP address.</param>
    /// <returns><c>true</c> if private or reserved; otherwise <c>false</c>.</returns>
    public static bool IsPrivateOrReservedIpAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> bytes = stackalloc byte[4];
            if (!address.TryWriteBytes(bytes, out _))
            {
                return true;
            }

            return IsReservedIpv4(bytes[0], bytes[1], bytes[2], bytes[3]);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any)
                || address.Equals(IPAddress.IPv6None)
                || address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast)
            {
                return true;
            }

            Span<byte> bytes = stackalloc byte[16];
            if (!address.TryWriteBytes(bytes, out _))
            {
                return true;
            }

            // Unique Local Address (fc00::/7)
            if ((bytes[0] & 0xFE) == 0xFC)
            {
                return true;
            }

            // Documentation prefix 2001:db8::/32
            if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8)
            {
                return true;
            }

            return false;
        }

        return true;
    }

    private static bool IsReservedIpv4(byte b0, byte b1, byte b2, byte b3)
    {
        if (b0 == 0 || b0 == 127)
        {
            return true;
        }

        if (b0 == 10)
        {
            return true;
        }

        if (b0 == 100 && b1 >= 64 && b1 <= 127)
        {
            return true;
        }

        if (b0 == 169 && b1 == 254)
        {
            return true;
        }

        if (b0 == 172 && b1 >= 16 && b1 <= 31)
        {
            return true;
        }

        if (b0 == 192 && b1 == 0 && (b2 == 0 || b2 == 2))
        {
            return true;
        }

        if (b0 == 192 && b1 == 168)
        {
            return true;
        }

        if (b0 == 198 && (b1 == 18 || b1 == 19 || (b1 == 51 && b2 == 100)))
        {
            return true;
        }

        if (b0 == 203 && b1 == 0 && b2 == 113)
        {
            return true;
        }

        if (b0 >= 224)
        {
            return true;
        }

        _ = b3;
        return false;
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
