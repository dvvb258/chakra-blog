using FluentValidation;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 绑定 GitHub 账号命令参数验证器
/// </summary>
public sealed class BindGithubCommandValidator : AbstractValidator<BindGithubCommand>
{
    public BindGithubCommandValidator()
    {
        RuleFor(x => x.UserId)
            .GreaterThan(0).WithMessage("用户ID非法");

        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("GitHub 授权码不能为空")
            .MaximumLength(200).WithMessage("GitHub 授权码长度非法");
    }
}
