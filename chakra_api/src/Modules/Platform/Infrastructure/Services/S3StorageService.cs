using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Application.Common;
using SharedKernel.Application.Exceptions;

namespace Platform.Infrastructure.Services;

/// <summary>
/// S3-compatible object storage implementation of <see cref="IStorageService"/>.
/// </summary>
public sealed class S3StorageService : IStorageService, IDisposable
{
    private readonly S3StorageSettings _settings;
    private readonly ILogger<S3StorageService> _logger;
    private readonly object _lock = new();
    private AmazonS3Client? _client;

    /// <summary>
    /// Initializes a new instance of the <see cref="S3StorageService"/> class.
    /// </summary>
    /// <param name="options">S3 storage configuration options.</param>
    /// <param name="logger">Logger instance.</param>
    public S3StorageService(
        IOptions<S3StorageSettings> options,
        ILogger<S3StorageService> logger)
    {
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
        var client = GetClient();

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".jpg";
        }

        var uploadContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        var safeFileName = $"{Guid.NewGuid():N}{extension}";
        var key = $"uploads/{DateTime.UtcNow:yyyy/MM}/{safeFileName}";

        try
        {
            var request = new PutObjectRequest
            {
                BucketName = _settings.BucketName.Trim(),
                Key = key,
                InputStream = stream,
                ContentType = uploadContentType,
                DisablePayloadSigning = true,
            };

            await client.PutObjectAsync(request, cancellationToken);

            var publicBase = string.IsNullOrWhiteSpace(_settings.PublicUrl)
                ? $"{_settings.ServiceUrl.TrimEnd('/')}/{_settings.BucketName.Trim()}"
                : _settings.PublicUrl.TrimEnd('/');

            if (!publicBase.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !publicBase.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                publicBase = $"https://{publicBase}";
            }

            var fullUrl = $"{publicBase}/{key}";
            _logger.LogInformation("Uploaded file to S3 storage: Key={Key}, Url={Url}", key, fullUrl);

            return fullUrl;
        }
        catch (AmazonS3Exception ex)
        {
            _logger.LogError(ex, "S3 storage upload failed: Code={ErrorCode}, Message={Message}", ex.ErrorCode, ex.Message);
            throw new BusinessException($"Object storage service returned an error: {ex.Message}", 502, "PLATFORM.S3_UPSTREAM_ERROR");
        }
        catch (Exception ex) when (ex is not BusinessException)
        {
            _logger.LogError(ex, "Unexpected error uploading file to S3 storage");
            throw new BusinessException("Failed to upload file to object storage.", 500, "PLATFORM.STORAGE_ERROR");
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            return;
        }

        var client = GetClient();

        try
        {
            string key;
            if (Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri))
            {
                var path = uri.AbsolutePath.TrimStart('/');
                var bucket = _settings.BucketName.Trim();

                key = path.StartsWith(bucket + "/", StringComparison.OrdinalIgnoreCase)
                    ? path[(bucket.Length + 1)..]
                    : path;
            }
            else
            {
                key = fileUrl.TrimStart('/');
            }

            var request = new DeleteObjectRequest
            {
                BucketName = _settings.BucketName.Trim(),
                Key = key,
            };

            await client.DeleteObjectAsync(request, cancellationToken);
            _logger.LogInformation("Deleted file from S3 storage: Key={Key}", key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete file from S3 storage: Url={Url}", fileUrl);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client?.Dispose();
    }

    private AmazonS3Client GetClient()
    {
        if (_client != null)
        {
            return _client;
        }

        lock (_lock)
        {
            if (_client != null)
            {
                return _client;
            }

            if (string.IsNullOrWhiteSpace(_settings.ServiceUrl) ||
                string.IsNullOrWhiteSpace(_settings.AccessKey) ||
                string.IsNullOrWhiteSpace(_settings.SecretKey) ||
                string.IsNullOrWhiteSpace(_settings.BucketName))
            {
                throw new BusinessException(
                    "S3-compatible storage is not fully configured (ServiceUrl, AccessKey, SecretKey, BucketName).",
                    500,
                    "PLATFORM.STORAGE_NOT_CONFIGURED");
            }

            var credentials = new BasicAWSCredentials(_settings.AccessKey.Trim(), _settings.SecretKey.Trim());
            var config = new AmazonS3Config
            {
                ServiceURL = _settings.ServiceUrl.Trim(),
                AuthenticationRegion = string.IsNullOrWhiteSpace(_settings.Region) ? "auto" : _settings.Region.Trim(),
                ForcePathStyle = _settings.ForcePathStyle,
            };

            _client = new AmazonS3Client(credentials, config);
            return _client;
        }
    }
}
