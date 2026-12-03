using FluentValidation;
using Identity.Domain.Enums;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 更新系统菜单命令参数验证器
/// </summary>
public sealed class UpdateMenuCommandValidator : AbstractValidator<UpdateMenuCommand>
{
    public UpdateMenuCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("菜单ID非法");

        RuleFor(x => x.Request)
            .NotNull().WithMessage("请求体不能为空");

        When(x => x.Request != null, () =>
        {
            RuleFor(x => x.Request.Name)
                .NotEmpty().WithMessage("菜单名称不能为空")
                .MaximumLength(50).WithMessage("菜单名称长度不能超过50个字符");

            RuleFor(x => x.Request.Path)
                .NotEmpty().When(x => x.Request.Type.HasValue && x.Request.Type.Value != (int)MenuType.Button)
                .WithMessage("路由路径不能为空")
                .MaximumLength(100).WithMessage("路由路径长度不能超过100个字符");

            RuleFor(x => x.Request.PermissionCode)
                .MaximumLength(50).WithMessage("权限标识长度不能超过50个字符");

            RuleFor(x => x.Request.Icon)
                .MaximumLength(50).WithMessage("图标标识长度不能超过50个字符");
        });
    }
}
