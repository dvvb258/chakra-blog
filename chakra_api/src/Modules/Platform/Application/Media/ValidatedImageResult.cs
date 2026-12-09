namespace Platform.Application.Media;

/// <summary>
/// Server-verified image metadata derived from file magic headers and extension checks.
/// </summary>
/// <param name="CanonicalContentType">Canonical MIME content type inferred by the server.</param>
/// <param name="CanonicalExtension">Normalized lowercase file extension.</param>
public sealed record ValidatedImageResult(string CanonicalContentType, string CanonicalExtension);
