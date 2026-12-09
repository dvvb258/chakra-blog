using FluentValidation;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 更新角色命令参数验证器
/// </summary>
public sealed class UpdateRoleCommandValidator : AbstractValidator<UpdateRoleCommand>
{
    public UpdateRoleCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("角色ID非法");

        RuleFor(x => x.Request)
            .NotNull().WithMessage("请求体不能为空");

        When(x => x.Request != null, () =>
        {
            RuleFor(x => x.Request.Name)
                .NotEmpty().WithMessage("角色名称不能为空")
                .MaximumLength(50).WithMessage("角色名称长度不能超过50个字符");

            RuleFor(x => x.Request.Description)
                .MaximumLength(200).WithMessage("角色描述长度不能超过200个字符");
        });
    }
}
