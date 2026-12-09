using Microsoft.AspNetCore.Hosting;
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
    private readonly ILogger<LocalStorageService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalStorageService"/> class.
    /// </summary>
    /// <param name="options">Validated local storage options.</param>
    /// <param name="environment">Web host environment.</param>
    /// <param name="logger">Logger instance.</param>
    public LocalStorageService(
        IOptions<LocalStorageSettings> options,
        IWebHostEnvironment environment,
        ILogger<LocalStorageService> logger)
    {
        _settings = options.Value;
        _environment = environment;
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

        var now = DateTime.UtcNow;
        var physicalBasePath = _settings.ResolvePhysicalRoot(_environment.ContentRootPath);
        var physicalTargetDir = Path.Combine(physicalBasePath, now.ToString("yyyy"), now.ToString("MM"));
        Directory.CreateDirectory(physicalTargetDir);

        var finalFileName = $"{SnowflakeIdGenerator.NextId()}{ext}";
        var physicalFilePath = Path.Combine(physicalTargetDir, finalFileName);

        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        await using (var fileStream = new FileStream(physicalFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await stream.CopyToAsync(fileStream, cancellationToken);
        }

        _logger.LogInformation("Stored file locally at {Path}", physicalFilePath);

        var urlSubPath = $"{_settings.GetNormalizedRequestPath()}/{now:yyyy}/{now:MM}/{finalFileName}";
        return string.IsNullOrWhiteSpace(_settings.PublicUrl)
            ? urlSubPath
            : $"{_settings.PublicUrl.TrimEnd('/')}{urlSubPath}";
    }

    /// <inheritdoc />
    public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            return Task.CompletedTask;
        }

        var requestPath = _settings.GetNormalizedRequestPath();
        var pathOnly = Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri)
            ? uri.AbsolutePath
            : fileUrl;

        if (!pathOnly.StartsWith(requestPath + "/", StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        var physicalBasePath = _settings.ResolvePhysicalRoot(_environment.ContentRootPath);
        var relativePath = pathOnly[requestPath.Length..].TrimStart('/', '\\');

        var fullBasePath = Path.GetFullPath(physicalBasePath);
        if (!fullBasePath.EndsWith(Path.DirectorySeparatorChar))
        {
            fullBasePath += Path.DirectorySeparatorChar;
        }

        var fullTargetPath = Path.GetFullPath(Path.Combine(physicalBasePath, relativePath));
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

        return Task.CompletedTask;
    }
}
