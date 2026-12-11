using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Infrastructure.Persistence;
using Chakra.Modules.System.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Application.Configs;

/// <summary>
/// Command to soft-delete a platform configuration entry by key.
/// </summary>
/// <param name="Key">Unique configuration key.</param>
public sealed record DeleteSystemConfigCommand(string Key) : ICommand<Result>;

/// <summary>
/// Soft-deletes a configuration entry and evicts associated cache keys.
/// </summary>
public sealed class DeleteSystemConfigHandler(SystemDbContext dbContext, ICacheService cacheService)
    : ICommandHandler<DeleteSystemConfigCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteSystemConfigCommand request, CancellationToken cancellationToken)
    {
        var normalizedKey = request.Key.Trim();
        var entity = await dbContext.SystemConfigs
            .FirstOrDefaultAsync(x => x.Key == normalizedKey, cancellationToken);

        if (entity is null)
            return Result.NotFound("PLATFORM.CONFIG_NOT_FOUND", $"Configuration key '{normalizedKey}' was not found.");

        entity.SoftDelete();
        await dbContext.SaveChangesAsync(cancellationToken);

        await cacheService.RemoveAsync(SystemCacheKeys.Config(normalizedKey), cancellationToken);
        await cacheService.RemoveAsync(SystemCacheKeys.PublicConfigs, cancellationToken);

        return Result.Success();
    }
}
