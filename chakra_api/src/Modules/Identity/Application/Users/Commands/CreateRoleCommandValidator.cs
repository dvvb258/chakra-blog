using FluentValidation;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 创建角色命令参数验证器
/// </summary>
public sealed class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleCommandValidator()
    {
        RuleFor(x => x.Request)
            .NotNull().WithMessage("请求体不能为空");

        When(x => x.Request != null, () =>
        {
            RuleFor(x => x.Request.Code)
                .NotEmpty().WithMessage("角色代号不能为空")
                .MaximumLength(30).WithMessage("角色代号长度不能超过30个字符");

            RuleFor(x => x.Request.Name)
                .NotEmpty().WithMessage("角色名称不能为空")
                .MaximumLength(50).WithMessage("角色名称长度不能超过50个字符");

            RuleFor(x => x.Request.Description)
                .MaximumLength(200).WithMessage("角色描述长度不能超过200个字符");
        });
    }
}
