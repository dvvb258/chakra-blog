using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Application.Common;
using SharedKernel.Application.Exceptions;
using SharedKernel.Domain;

namespace Platform.Infrastructure.Services;

/// <summary>
/// Local filesystem implementation of <see cref="IStorageService"/> with path-traversal protection.
/// </summary>
public sealed class LocalStorageService : IStorageService
{
    private readonly LocalStorageSettings _settings;
    private readonly IWebHostEnvironment _environment;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<LocalStorageService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalStorageService"/> class.
    /// </summary>
    /// <param name="options">Local storage options.</param>
    /// <param name="environment">Web host environment.</param>
    /// <param name="httpContextAccessor">HTTP context accessor.</param>
    /// <param name="logger">Logger instance.</param>
    public LocalStorageService(
        IOptions<LocalStorageSettings> options,
        IWebHostEnvironment environment,
        IHttpContextAccessor httpContextAccessor,
        ILogger<LocalStorageService> logger)
    {
        _settings = options.Value;
        _environment = environment;
        _httpContextAccessor = httpContextAccessor;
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

        var uploadDir = string.IsNullOrWhiteSpace(_settings.UploadDir) ? "uploads" : _settings.UploadDir.Trim();
        var physicalBasePath = Path.IsPathRooted(uploadDir)
            ? uploadDir
            : Path.Combine(_environment.ContentRootPath, uploadDir);

        var now = DateTime.UtcNow;
        var relativeSubDir = Path.Combine(now.ToString("yyyy"), now.ToString("MM"));
        var physicalTargetDir = Path.Combine(physicalBasePath, relativeSubDir);

        try
        {
            if (!Directory.Exists(physicalTargetDir))
            {
                Directory.CreateDirectory(physicalTargetDir);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Insufficient permissions to create local upload directory: {Path}", physicalTargetDir);
            throw new BusinessException(
                $"Local storage directory [{physicalTargetDir}] is not writable. Check volume permissions.",
                500,
                "PLATFORM.STORAGE_PERMISSION_DENIED");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create local upload directory: {Path}", physicalTargetDir);
            throw new BusinessException(
                $"Failed to prepare local storage directory: {ex.Message}",
                500,
                "PLATFORM.STORAGE_ERROR");
        }

        var uniqueId = SnowflakeIdGenerator.NextId().ToString();
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".jpg";
        }

        var finalFileName = $"{uniqueId}{ext}";
        var physicalFilePath = Path.Combine(physicalTargetDir, finalFileName);

        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        try
        {
            await using var fileStream = new FileStream(physicalFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
            await stream.CopyToAsync(fileStream, cancellationToken);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Insufficient permissions to write uploaded file: {Path}", physicalFilePath);
            throw new BusinessException(
                $"Failed to write local storage file [{physicalFilePath}] due to insufficient permissions.",
                500,
                "PLATFORM.STORAGE_PERMISSION_DENIED");
        }

        _logger.LogInformation("Stored file locally at {Path}", physicalFilePath);

        var requestPath = string.IsNullOrWhiteSpace(_settings.RequestPath) ? "/uploads" : _settings.RequestPath.Trim();
        if (!requestPath.StartsWith('/'))
        {
            requestPath = "/" + requestPath;
        }

        requestPath = requestPath.TrimEnd('/');
        var urlSubPath = $"{requestPath}/{now:yyyy}/{now:MM}/{finalFileName}";

        if (!string.IsNullOrWhiteSpace(_settings.PublicUrl))
        {
            return $"{_settings.PublicUrl.TrimEnd('/')}{urlSubPath}";
        }

        _ = _httpContextAccessor;
        return urlSubPath;
    }

    /// <inheritdoc />
    public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            return Task.CompletedTask;
        }

        try
        {
            var uploadDir = string.IsNullOrWhiteSpace(_settings.UploadDir) ? "uploads" : _settings.UploadDir.Trim();
            var physicalBasePath = Path.IsPathRooted(uploadDir)
                ? uploadDir
                : Path.Combine(_environment.ContentRootPath, uploadDir);

            var requestPath = string.IsNullOrWhiteSpace(_settings.RequestPath) ? "/uploads" : _settings.RequestPath.Trim();
            if (!requestPath.StartsWith('/'))
            {
                requestPath = "/" + requestPath;
            }

            var pathOnly = Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri)
                ? uri.AbsolutePath
                : fileUrl;

            if (pathOnly.StartsWith(requestPath, StringComparison.OrdinalIgnoreCase))
            {
                var relativePath = pathOnly[requestPath.Length..].TrimStart('/', '\\');
                var physicalPath = Path.Combine(physicalBasePath, relativePath);

                var fullBasePath = Path.GetFullPath(physicalBasePath);
                if (!fullBasePath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                {
                    fullBasePath += Path.DirectorySeparatorChar;
                }

                var fullTargetPath = Path.GetFullPath(physicalPath);

                // Ensure the resolved path stays strictly inside the configured upload root.
                if (!fullTargetPath.StartsWith(fullBasePath, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning(
                        "Blocked path-traversal delete attempt outside upload root: {Url} -> {ResolvedPath}",
                        fileUrl,
                        fullTargetPath);
                    return Task.CompletedTask;
                }

                if (File.Exists(fullTargetPath))
                {
                    File.Delete(fullTargetPath);
                    _logger.LogInformation("Deleted local file at {Path}", fullTargetPath);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete local file: {Url}", fileUrl);
        }

        return Task.CompletedTask;
    }
}
