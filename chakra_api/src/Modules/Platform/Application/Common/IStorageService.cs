namespace Platform.Application.Common;

/// <summary>
/// Pluggable object/file storage service contract.
/// </summary>
public interface IStorageService
{
    /// <summary>
    /// Uploads a file stream to the configured storage provider.
    /// </summary>
    /// <param name="stream">File binary stream.</param>
    /// <param name="fileName">Original file name or relative path.</param>
    /// <param name="contentType">Validated MIME content type.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Public URL or relative request path of the stored file.</returns>
    Task<string> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a previously uploaded file from storage.
    /// </summary>
    /// <param name="fileUrl">Public URL or relative request path.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default);
}
