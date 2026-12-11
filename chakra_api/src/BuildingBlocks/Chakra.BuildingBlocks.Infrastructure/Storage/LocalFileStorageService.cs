using System.Net.Http.Headers;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Exceptions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Chakra.BuildingBlocks.Infrastructure.Storage;

/// <summary>
/// Local filesystem implementation of <see cref="IStorageService"/> with date partitioning,
/// size enforcement, and strict path-traversal containment checks.
/// </summary>
public sealed class LocalFileStorageService : IStorageService
{
    private const int PayloadTooLargeStatusCode = 413;
    private readonly string _rootPath;
    private readonly long _maxFileSizeBytes;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalFileStorageService"/> class.
    /// </summary>
    /// <param name="environment">Host environment providing content root path.</param>
    /// <param name="options">Storage configuration options.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public LocalFileStorageService(
        IHostEnvironment environment,
        IOptions<StorageOptions> options,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(options);

        var basePath = options.Value.LocalBasePath;
        var combined = Path.IsPathRooted(basePath)
            ? basePath
            : Path.Combine(environment.ContentRootPath, basePath);

        _rootPath = Path.GetFullPath(combined);
        _maxFileSizeBytes = options.Value.MaxFileSizeBytes;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<string> SaveAsync(
        Stream content,
        string fileName,
        string contentType,
        string? folder = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        if (!MediaTypeHeaderValue.TryParse(contentType, out var parsedMediaType)
            || string.IsNullOrWhiteSpace(parsedMediaType.MediaType)
            || !parsedMediaType.MediaType.Contains('/'))
        {
            throw new DomainException("Invalid MIME content type.", "STORAGE.INVALID_CONTENT_TYPE");
        }

        if (content.CanSeek && content.Length > _maxFileSizeBytes)
        {
            throw new DomainException(
                $"File exceeds the maximum allowed size of {_maxFileSizeBytes} bytes.",
                "STORAGE.FILE_TOO_LARGE",
                PayloadTooLargeStatusCode);
        }

        var utcNow = _timeProvider.GetUtcNow();
        var extension = SanitizeExtension(Path.GetExtension(fileName));
        var generatedName = $"{Guid.NewGuid():N}{extension}";

        var safeFolder = SanitizeFolder(folder);
        var dateSegment = $"{utcNow:yyyy}/{utcNow:MM}/{utcNow:dd}";
        var objectKey = string.IsNullOrEmpty(safeFolder)
            ? $"{dateSegment}/{generatedName}"
            : $"{safeFolder}/{dateSegment}/{generatedName}";

        var physicalPath = ResolveSafePhysicalPath(objectKey);
        var directory = Path.GetDirectoryName(physicalPath)!;
        Directory.CreateDirectory(directory);

        try
        {
            await using var target = new FileStream(
                physicalPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);

            await CopyWithLimitAsync(content, target, _maxFileSizeBytes, cancellationToken);
        }
        catch
        {
            if (File.Exists(physicalPath))
            {
                File.Delete(physicalPath);
            }

            throw;
        }

        return objectKey;
    }

    /// <inheritdoc />
    public Task<Stream?> OpenReadAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(objectKey))
        {
            return Task.FromResult<Stream?>(null);
        }

        var physicalPath = ResolveSafePhysicalPath(objectKey);
        try
        {
            Stream stream = new FileStream(
                physicalPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true);

            return Task.FromResult<Stream?>(stream);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    /// <inheritdoc />
    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(objectKey))
        {
            return Task.CompletedTask;
        }

        var physicalPath = ResolveSafePhysicalPath(objectKey);
        if (File.Exists(physicalPath))
        {
            File.Delete(physicalPath);
        }

        return Task.CompletedTask;
    }

    private string ResolveSafePhysicalPath(string objectKey)
    {
        var normalizedRelative = objectKey.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var candidate = Path.GetFullPath(Path.Combine(_rootPath, normalizedRelative));
        var rootWithSeparator = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Invalid storage object key path.", "STORAGE.INVALID_KEY");
        }

        return candidate;
    }

    private static string SanitizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return string.Empty;
        }

        var segments = folder.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var segment in segments)
        {
            if (segment is "." or ".." || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new DomainException("Invalid storage folder segment.", "STORAGE.INVALID_FOLDER");
            }
        }

        return string.Join('/', segments);
    }

    private static string SanitizeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension) || extension.Length > 16)
        {
            return string.Empty;
        }

        foreach (var ch in extension)
        {
            if (ch != '.' && !char.IsAsciiLetterOrDigit(ch))
            {
                return string.Empty;
            }
        }

        return extension.ToLowerInvariant();
    }

    private static async Task CopyWithLimitAsync(
        Stream source,
        Stream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long totalRead = 0;

        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
            if (totalRead > maxBytes)
            {
                throw new DomainException(
                    $"File exceeds the maximum allowed size of {maxBytes} bytes.",
                    "STORAGE.FILE_TOO_LARGE",
                    PayloadTooLargeStatusCode);
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }
}
