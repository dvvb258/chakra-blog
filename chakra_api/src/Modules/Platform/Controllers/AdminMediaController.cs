using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Platform.Application.Common;
using Platform.Application.Media;
using Platform.Application.Media.DTOs;
using SharedKernel.Api;
using SharedKernel.Application;
using SharedKernel.Application.Attributes;
using SharedKernel.Application.Exceptions;

namespace Platform.Controllers;

/// <summary>
/// 管理端媒体与文件存储控制器（对接 S3 兼容对象存储或本地存储）
/// </summary>
[Authorize]
[RequirePermission(
    PlatformPermissions.MediaUpload,
    PlatformPermissions.SettingsManage)]
[Route("api/admin/media")]
public class AdminMediaController : BaseApiController
{
    private const long MaxFileSize = 15 * 1024 * 1024;
    private readonly IStorageService _storageService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminMediaController"/> class.
    /// </summary>
    /// <param name="storageService">对象存储服务</param>
    public AdminMediaController(IStorageService storageService)
    {
        _storageService = storageService;
    }

    /// <summary>
    /// 上传媒体图片文件至对象存储或本地静态目录
    /// </summary>
    /// <param name="file">上传的图片文件（multipart/form-data）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>上传后的公共 URL 与元数据</returns>
    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ApiResult<UploadMediaResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UploadAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new BusinessException("请选择需要上传的文件", 400);
        }

        if (file.Length > MaxFileSize)
        {
            throw new BusinessException($"文件大小不能超过 {MaxFileSize / (1024 * 1024)}MB", 400);
        }

        var safeFileName = Path.GetFileName(file.FileName);
        using var stream = file.OpenReadStream();
        var validated = ImageUploadValidator.ValidateAndDetect(stream, safeFileName, file.ContentType);

        var url = await _storageService.UploadAsync(stream, safeFileName, validated.CanonicalContentType, cancellationToken);

        var result = new UploadMediaResultDto
        {
            Url = url,
            FileName = safeFileName,
            Size = file.Length,
        };

        return Success(result, "文件上传成功");
    }
}
