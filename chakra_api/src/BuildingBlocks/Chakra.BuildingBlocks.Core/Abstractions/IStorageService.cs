namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Object/file storage abstraction decoupling upload handlers from local disk or S3-compatible providers.
/// </summary>
public interface IStorageService
{
    /// <summary>
    /// Saves a file stream and returns its stored relative path or object key.
    /// </summary>
    /// <param name="content">File stream.</param>
    /// <param name="fileName">Original file name.</param>
    /// <param name="contentType">Validated MIME content type.</param>
    /// <param name="folder">Optional logical sub-folder or bucket prefix.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Stored relative path or object key.</returns>
    Task<string> SaveAsync(
        Stream content,
        string fileName,
        string contentType,
        string? folder = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a readable stream for the specified stored object key.
    /// </summary>
    /// <param name="objectKey">Stored relative path or object key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Readable stream if the object exists; otherwise <c>null</c>.</returns>
    Task<Stream?> OpenReadAsync(string objectKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a stored object if it exists.
    /// </summary>
    /// <param name="objectKey">Stored relative path or object key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default);
}
