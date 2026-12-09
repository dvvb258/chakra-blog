using System.Text.Json;
using FluentValidation;
using SharedKernel.Common;

namespace Platform.Application.Settings.Commands;

/// <summary>
/// 更新系统设置命令参数验证器
/// </summary>
public sealed class UpdateSystemSettingsCommandValidator : AbstractValidator<UpdateSystemSettingsCommand>
{
    private const int MaxConfigLength = 64 * 1024;
    private static readonly string[] ForbiddenKeys = ["__proto__", "constructor", "prototype"];

    public UpdateSystemSettingsCommandValidator()
    {
        RuleFor(x => x.ConfigJson)
            .NotEmpty().WithMessage("系统配置不能为空")
            .MaximumLength(MaxConfigLength).WithMessage("系统配置内容不能超过 64KB")
            .Must(BeJsonObject).WithMessage("系统配置必须是合法的 JSON 对象")
            .Must(NotContainForbiddenKeys).WithMessage("系统配置包含非法字段名")
            .Must(HaveValidSystemUrl).WithMessage("系统地址必须是 http(s):// 开头的完整地址")
            .Must(HaveValidContactEmail).WithMessage("联系邮箱格式不合法")
            .Must(HaveSafeImageUrls).WithMessage("Logo、头像或图标路径必须是安全的站内路径或 http(s):// 地址");
    }

    private static bool HaveValidSystemUrl(string json)
    {
        if (!TryParseObjectRoot(json, out var document))
        {
            return true;
        }

        using (document)
        {
            if (!document!.RootElement.TryGetProperty("url", out var urlElement)
                || urlElement.ValueKind == JsonValueKind.Null)
            {
                return true;
            }

            return urlElement.ValueKind == JsonValueKind.String
                && UrlSafety.IsHttpOrHttpsUrl(urlElement.GetString());
        }
    }

    private static bool HaveValidContactEmail(string json)
    {
        if (!TryParseObjectRoot(json, out var document))
        {
            return true;
        }

        using (document)
        {
            if (!document!.RootElement.TryGetProperty("contactEmail", out var emailElement)
                || emailElement.ValueKind == JsonValueKind.Null)
            {
                return true;
            }

            if (emailElement.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var email = emailElement.GetString();
            return string.IsNullOrWhiteSpace(email) || UrlSafety.IsSafeEmail(email);
        }
    }

    private static bool HaveSafeImageUrls(string json)
    {
        if (!TryParseObjectRoot(json, out var document))
        {
            return true;
        }

        using (document)
        {
            var root = document!.RootElement;
            return IsSafeOptionalImageProperty(root, "logo")
                && IsSafeOptionalImageProperty(root, "favicon")
                && IsSafeOptionalImageProperty(root, "avatar");
        }
    }

    private static bool IsSafeOptionalImageProperty(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var value = element.GetString();
        return string.IsNullOrWhiteSpace(value) || UrlSafety.IsSafeHttpOrRelativePath(value);
    }

    private static bool TryParseObjectRoot(string json, out JsonDocument? document)
    {
        document = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            var parsed = JsonDocument.Parse(json);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                parsed.Dispose();
                return false;
            }

            document = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool BeJsonObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool NotContainForbiddenKeys(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return !ContainsForbiddenKey(document.RootElement);
        }
        catch (JsonException)
        {
            return true;
        }
    }

    private static bool ContainsForbiddenKey(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (ForbiddenKeys.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    if (ContainsForbiddenKey(property.Value))
                    {
                        return true;
                    }
                }

                return false;

            case JsonValueKind.Array:
                return element.EnumerateArray().Any(ContainsForbiddenKey);

            default:
                return false;
        }
    }
}
