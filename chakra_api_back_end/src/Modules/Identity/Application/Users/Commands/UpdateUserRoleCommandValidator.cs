using FluentValidation;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 更新用户角色命令参数验证器
/// </summary>
public sealed class UpdateUserRoleCommandValidator : AbstractValidator<UpdateUserRoleCommand>
{
    public UpdateUserRoleCommandValidator()
    {
        RuleFor(x => x.UserId)
            .GreaterThan(0).WithMessage("用户ID非法");

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("目标角色不能为空")
            .MaximumLength(30).WithMessage("角色代号长度不能超过30个字符");
    }
}
