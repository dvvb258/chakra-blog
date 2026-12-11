using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Contracts;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Configs;

/// <summary>
/// Command to create or update a platform configuration entry (full replacement PUT semantics).
/// </summary>
/// <param name="Key">Unique configuration key.</param>
/// <param name="Value">Configuration value.</param>
/// <param name="Group">Logical configuration group.</param>
/// <param name="Description">Optional description.</param>
/// <param name="IsPublic">Whether exposed publicly.</param>
/// <param name="ExpectedVersion">Optional optimistic concurrency version when updating an existing key.</param>
public sealed record UpsertSystemConfigCommand(
    string Key,
    string Value,
    string Group,
    string? Description,
    bool IsPublic,
    int? ExpectedVersion = null) : ICommand<Result<SystemConfigDto>>;

/// <summary>
/// Validator for <see cref="UpsertSystemConfigCommand"/>.
/// </summary>
public sealed class UpsertSystemConfigCommandValidator : AbstractValidator<UpsertSystemConfigCommand>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UpsertSystemConfigCommandValidator"/> class.
    /// </summary>
    public UpsertSystemConfigCommandValidator()
    {
        RuleFor(x => x.Key)
            .NotEmpty()
            .MaximumLength(128)
            .Matches(@"^[a-zA-Z0-9._-]+$")
            .WithMessage("Configuration key may only contain letters, digits, '.', '_', and '-'.");

        RuleFor(x => x.Value).NotNull().MaximumLength(4000);
        RuleFor(x => x.Group).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Description).MaximumLength(512);
    }
}

/// <summary>
/// Handles creation or update of a <see cref="SystemConfig"/> entry using EF Core,
/// optimistic concurrency checking, and cache eviction.
/// </summary>
public sealed class UpsertSystemConfigHandler(SystemDbContext dbContext, ICacheService cacheService)
    : ICommandHandler<UpsertSystemConfigCommand, Result<SystemConfigDto>>
{
    /// <inheritdoc />
    public async Task<Result<SystemConfigDto>> Handle(
        UpsertSystemConfigCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedKey = request.Key.Trim();
        var existing = await dbContext.SystemConfigs
            .FirstOrDefaultAsync(x => x.Key == normalizedKey, cancellationToken);

        SystemConfig entity;
        if (existing is null)
        {
            entity = SystemConfig.Create(
                normalizedKey,
                request.Value,
                request.Group,
                request.Description,
                request.IsPublic);
            dbContext.SystemConfigs.Add(entity);
        }
        else
        {
            if (request.ExpectedVersion.HasValue)
            {
                dbContext.Entry(existing).Property(x => x.Version).OriginalValue = request.ExpectedVersion.Value;
            }

            existing.Update(
                request.Value,
                request.Group,
                request.Description,
                request.IsPublic);
            entity = existing;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await cacheService.RemoveAsync(SystemCacheKeys.Config(normalizedKey), cancellationToken);
        await cacheService.RemoveAsync(SystemCacheKeys.PublicConfigs, cancellationToken);

        return Result.Success(new SystemConfigDto(
            entity.Id,
            entity.Key,
            entity.Value,
            entity.Group,
            entity.Description,
            entity.IsPublic,
            entity.Version,
            entity.UpdatedAt));
    }
}
