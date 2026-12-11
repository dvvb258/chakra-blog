using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Pagination;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.Platform.Contracts;
using Chakra.Modules.Platform.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Platform.Application.Configs;

/// <summary>
/// Paginated query for administrative system configuration entries.
/// </summary>
/// <param name="Group">Optional group filter.</param>
/// <param name="Keyword">Optional keyword filter.</param>
/// <param name="PageIndex">1-based page index.</param>
/// <param name="PageSize">Page size (1..100).</param>
public sealed record GetSystemConfigsQuery(
    string? Group = null,
    string? Keyword = null,
    int PageIndex = 1,
    int PageSize = 20) : IQuery<Result<PagedResult<SystemConfigDto>>>;

/// <summary>
/// Validator for <see cref="GetSystemConfigsQuery"/>.
/// </summary>
public sealed class GetSystemConfigsQueryValidator : AbstractValidator<GetSystemConfigsQuery>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetSystemConfigsQueryValidator"/> class.
    /// </summary>
    public GetSystemConfigsQueryValidator()
    {
        RuleFor(x => x.PageIndex).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

/// <summary>
/// Handles <see cref="GetSystemConfigsQuery"/> using read-only EF Core projection.
/// </summary>
public sealed class GetSystemConfigsHandler(PlatformDbContext dbContext)
    : IQueryHandler<GetSystemConfigsQuery, Result<PagedResult<SystemConfigDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<SystemConfigDto>>> Handle(
        GetSystemConfigsQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.SystemConfigs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Group))
        {
            var group = request.Group.Trim();
            query = query.Where(x => x.Group == group);
        }

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.Key.ToLower().Contains(keyword)
                || (x.Description != null && x.Description.ToLower().Contains(keyword)));
        }

        var safePageIndex = Math.Max(1, request.PageIndex);
        var safePageSize = Math.Clamp(request.PageSize, 1, 100);
        var total = await query.LongCountAsync(cancellationToken);

        var items = await query
            .OrderBy(x => x.Group)
            .ThenBy(x => x.Key)
            .Skip((safePageIndex - 1) * safePageSize)
            .Take(safePageSize)
            .Select(x => new SystemConfigDto(
                x.Id,
                x.Key,
                x.Value,
                x.Group,
                x.Description,
                x.IsPublic,
                x.Version,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResult<SystemConfigDto>
        {
            Items = items,
            Total = total,
            PageIndex = safePageIndex,
            PageSize = safePageSize,
        });
    }
}
