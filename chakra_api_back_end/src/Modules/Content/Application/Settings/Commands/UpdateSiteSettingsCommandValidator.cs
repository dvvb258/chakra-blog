using System.Text.Json;
using FluentValidation;
using SharedKernel.Common;

namespace Content.Application.Settings.Commands;

/// <summary>
/// 更新站点设置命令参数验证器
/// </summary>
public sealed class UpdateSiteSettingsCommandValidator : AbstractValidator<UpdateSiteSettingsCommand>
{
    /// <summary>
    /// 配置 JSON 最大体积（64KB），避免超大报文占用数据库与页面渲染资源
    /// </summary>
    private const int MaxConfigLength = 64 * 1024;

    /// <summary>
    /// 禁止出现的字段名（防止客户端原型污染与原型链篡改）
    /// </summary>
    private static readonly string[] ForbiddenKeys = ["__proto__", "constructor", "prototype"];

    public UpdateSiteSettingsCommandValidator()
    {
        RuleFor(x => x.ConfigJson)
            .NotEmpty().WithMessage("站点配置不能为空")
            .MaximumLength(MaxConfigLength).WithMessage("站点配置内容不能超过 64KB")
            .Must(BeJsonObject).WithMessage("站点配置必须是合法的 JSON 对象")
            .Must(NotContainForbiddenKeys).WithMessage("站点配置包含非法字段名")
            .Must(HaveValidSiteUrl).WithMessage("站点地址必须是 http(s):// 开头的完整地址")
            .Must(HaveValidSocialLinks).WithMessage("社交主页链接或联系邮箱格式不合法")
            .Must(HaveSafeImageUrls).WithMessage("头像、封面或图标路径必须是安全的站内路径或 http(s):// 地址");
    }

    /// <summary>
    /// 校验可选的 url 字段：存在时必须是绝对 HTTP(S) 地址，避免展示端 new URL() 抛错
    /// </summary>
    private static bool HaveValidSiteUrl(string json)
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

    /// <summary>
    /// 校验可选 socials.github 与 socials.email，防止注入 javascript: 等危险协议
    /// </summary>
    private static bool HaveValidSocialLinks(string json)
    {
        if (!TryParseObjectRoot(json, out var document))
        {
            return true;
        }

        using (document)
        {
            if (!document!.RootElement.TryGetProperty("socials", out var socialsElement)
                || socialsElement.ValueKind == JsonValueKind.Null)
            {
                return true;
            }

            if (socialsElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (socialsElement.TryGetProperty("github", out var githubElement)
                && githubElement.ValueKind != JsonValueKind.Null)
            {
                if (githubElement.ValueKind != JsonValueKind.String)
                {
                    return false;
                }

                var githubUrl = githubElement.GetString();
                if (!string.IsNullOrWhiteSpace(githubUrl) && !UrlSafety.IsHttpOrHttpsUrl(githubUrl))
                {
                    return false;
                }
            }

            if (socialsElement.TryGetProperty("email", out var emailElement)
                && emailElement.ValueKind != JsonValueKind.Null)
            {
                if (emailElement.ValueKind != JsonValueKind.String)
                {
                    return false;
                }

                var email = emailElement.GetString();
                if (!string.IsNullOrWhiteSpace(email) && !UrlSafety.IsSafeEmail(email))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// 校验可选媒体图片路径字段，拒绝 javascript:/data: 或协议相对跳转 //
    /// </summary>
    private static bool HaveSafeImageUrls(string json)
    {
        if (!TryParseObjectRoot(json, out var document))
        {
            return true;
        }

        using (document)
        {
            var root = document!.RootElement;
            return IsSafeOptionalImageProperty(root, "avatar")
                && IsSafeOptionalImageProperty(root, "defaultCover")
                && IsSafeOptionalImageProperty(root, "favicon")
                && IsSafeOptionalNestedImageProperty(root, "startupLoader", "icon")
                && IsSafeOptionalNestedImageProperty(root, "notFound", "image")
                && IsSafeOptionalNestedImageProperty(root, "backToTop", "icon");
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

    private static bool IsSafeOptionalNestedImageProperty(JsonElement root, string sectionName, string propertyName)
    {
        if (!root.TryGetProperty(sectionName, out var section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        return IsSafeOptionalImageProperty(section, propertyName);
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
        // 空值与非法 JSON 由其他规则负责报错，这里直接放行以避免重复提示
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
