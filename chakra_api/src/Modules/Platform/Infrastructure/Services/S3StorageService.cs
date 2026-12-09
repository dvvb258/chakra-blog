using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Application.Common;
using SharedKernel.Application.Exceptions;
using SharedKernel.Domain;

namespace Platform.Infrastructure.Services;

/// <summary>
/// S3-compatible object storage implementation of <see cref="IStorageService"/>.
/// </summary>
public sealed class S3StorageService : IStorageService
{
    private readonly IAmazonS3 _client;
    private readonly S3StorageSettings _settings;
    private readonly ILogger<S3StorageService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="S3StorageService"/> class.
    /// </summary>
    /// <param name="client">Configured S3 client.</param>
    /// <param name="options">Validated S3 storage configuration options.</param>
    /// <param name="logger">Logger instance.</param>
    public S3StorageService(
        IAmazonS3 client,
        IOptions<S3StorageSettings> options,
        ILogger<S3StorageService> logger)
    {
        _client = client;
        _settings = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<string> UploadAsync(
        Stream stream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(ext))
        {
            throw new BusinessException("File extension is required.", 400, "PLATFORM.MISSING_FILE_EXTENSION");
        }

        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        var key = $"uploads/{DateTime.UtcNow:yyyy/MM}/{SnowflakeIdGenerator.NextId()}{ext}";

        try
        {
            var request = new PutObjectRequest
            {
                BucketName = _settings.BucketName.Trim(),
                Key = key,
                InputStream = stream,
                ContentType = contentType,
                DisablePayloadSigning = true,
            };

            await _client.PutObjectAsync(request, cancellationToken);
        }
        catch (AmazonS3Exception ex)
        {
            _logger.LogError(ex, "S3 storage upload failed: Code={ErrorCode}, Message={Message}", ex.ErrorCode, ex.Message);
            throw new BusinessException($"Object storage service returned an error: {ex.Message}", 502, "PLATFORM.S3_UPSTREAM_ERROR");
        }

        var publicBase = string.IsNullOrWhiteSpace(_settings.PublicUrl)
            ? $"{_settings.ServiceUrl.TrimEnd('/')}/{_settings.BucketName.Trim()}"
            : _settings.PublicUrl.TrimEnd('/');

        var fullUrl = $"{publicBase}/{key}";
        _logger.LogInformation("Uploaded file to S3 storage: Key={Key}, Url={Url}", key, fullUrl);

        return fullUrl;
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            return;
        }

        var key = ResolveObjectKey(fileUrl);
        await _client.DeleteObjectAsync(
            new DeleteObjectRequest
            {
                BucketName = _settings.BucketName.Trim(),
                Key = key,
            },
            cancellationToken);

        _logger.LogInformation("Deleted file from S3 storage: Key={Key}", key);
    }

    private string ResolveObjectKey(string fileUrl)
    {
        if (!Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri))
        {
            return fileUrl.TrimStart('/');
        }

        var path = uri.AbsolutePath.TrimStart('/');
        var bucketPrefix = _settings.BucketName.Trim() + "/";
        return path.StartsWith(bucketPrefix, StringComparison.OrdinalIgnoreCase)
            ? path[bucketPrefix.Length..]
            : path;
    }
}
