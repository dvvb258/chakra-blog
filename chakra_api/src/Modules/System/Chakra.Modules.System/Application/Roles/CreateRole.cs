using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Roles;

/// <summary>Command to create a new RBAC role.</summary>
public sealed record CreateRoleCommand(string Code, string Name, string? Description) : ICommand<Result<RoleDto>>;

/// <summary>Validator for <see cref="CreateRoleCommand"/>.</summary>
public sealed class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    /// <summary>Initializes a new instance of the <see cref="CreateRoleCommandValidator"/> class.</summary>
    public CreateRoleCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(64).Matches(@"^[a-zA-Z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Description).MaximumLength(512);
    }
}

/// <summary>Handles <see cref="CreateRoleCommand"/>.</summary>
public sealed class CreateRoleHandler(SystemDbContext dbContext) : ICommandHandler<CreateRoleCommand, Result<RoleDto>>
{
    /// <inheritdoc />
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim().ToLowerInvariant();
        if (await dbContext.Roles.AnyAsync(r => r.Code == code, cancellationToken))
        {
            return Result<RoleDto>.Conflict("IDENTITY.ROLE_CODE_EXISTS", $"Role code '{code}' already exists.");
        }

        var role = Role.Create(code, request.Name, request.Description);
        dbContext.Roles.Add(role);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new RoleDto(role.Id, role.Code, role.Name, role.Description, role.IsSystem, [], []));
    }
}
