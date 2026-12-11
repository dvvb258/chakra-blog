using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Constants;

namespace Chakra.Modules.Identity.Application.Permissions;

/// <summary>
/// Query returning all permission metadata definitions aggregated from registered modules.
/// </summary>
public sealed record GetPermissionDefinitionsQuery : IQuery<Result<IReadOnlyList<PermissionMetadata>>>;

/// <summary>
/// Handles <see cref="GetPermissionDefinitionsQuery"/>.
/// </summary>
public sealed class GetPermissionDefinitionsHandler(IEnumerable<IPermissionDefinitionProvider> providers)
    : IQueryHandler<GetPermissionDefinitionsQuery, Result<IReadOnlyList<PermissionMetadata>>>
{
    /// <inheritdoc />
    public Task<Result<IReadOnlyList<PermissionMetadata>>> Handle(
        GetPermissionDefinitionsQuery request,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PermissionMetadata> items = providers
            .SelectMany(p => p.GetPermissions())
            .GroupBy(p => p.Code, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(p => p.Module, StringComparer.Ordinal)
            .ThenBy(p => p.Code, StringComparer.Ordinal)
            .ToList();

        return Task.FromResult(Result.Success(items));
    }
}
