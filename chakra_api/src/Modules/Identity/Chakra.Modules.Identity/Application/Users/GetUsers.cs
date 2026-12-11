using System.Data.Common;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Pagination;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Data.Dapper;
using Dapper;
using FluentValidation;

namespace Chakra.Modules.Identity.Application.Users;

/// <summary>
/// Administrative user list item DTO.
/// </summary>
public sealed record UserListItemDto
{
    /// <summary>Snowflake user ID.</summary>
    public long Id { get; init; }

    /// <summary>Username.</summary>
    public string Username { get; init; } = string.Empty;

    /// <summary>Nickname.</summary>
    public string Nickname { get; init; } = string.Empty;

    /// <summary>Optional email.</summary>
    public string? Email { get; init; }

    /// <summary>Optional avatar.</summary>
    public string? Avatar { get; init; }

    /// <summary>Active status.</summary>
    public bool IsActive { get; init; }

    /// <summary>Super-administrator flag.</summary>
    public bool IsSuperAdmin { get; init; }

    /// <summary>Creation timestamp in UTC.</summary>
    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>
/// Paginated user management query via Dapper against <c>identity.users</c>.
/// </summary>
/// <param name="Keyword">Optional username/nickname/email filter.</param>
/// <param name="IsActive">Optional active status filter.</param>
/// <param name="PageIndex">1-based page index.</param>
/// <param name="PageSize">Page size (1..100).</param>
public sealed record GetUsersQuery(
    string? Keyword = null,
    bool? IsActive = null,
    int PageIndex = 1,
    int PageSize = 20) : IQuery<Result<PagedResult<UserListItemDto>>>;

/// <summary>
/// Validator for <see cref="GetUsersQuery"/>.
/// </summary>
public sealed class GetUsersQueryValidator : AbstractValidator<GetUsersQuery>
{
    /// <summary>Initializes a new instance of the <see cref="GetUsersQueryValidator"/> class.</summary>
    public GetUsersQueryValidator()
    {
        RuleFor(x => x.PageIndex).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

/// <summary>
/// Handles <see cref="GetUsersQuery"/> using parameterized dynamic Dapper SQL.
/// </summary>
public sealed class GetUsersHandler(IDbConnectionFactory connectionFactory)
    : IQueryHandler<GetUsersQuery, Result<PagedResult<UserListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<UserListItemDto>>> Handle(
        GetUsersQuery request,
        CancellationToken cancellationToken)
    {
        var safePageIndex = Math.Max(1, request.PageIndex);
        var safePageSize = Math.Clamp(request.PageSize, 1, 100);
        var offset = PaginationHelper.CalculateOffset(safePageIndex, safePageSize);

        var parameters = new DynamicParameters();
        var conditions = new List<string> { "is_del = false" };

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            conditions.Add("(username ILIKE @keyword ESCAPE '\\' OR nickname ILIKE @keyword ESCAPE '\\' OR email ILIKE @keyword ESCAPE '\\')");
            parameters.Add("keyword", SqlLikeHelper.WrapContainsPattern(request.Keyword));
        }

        if (request.IsActive.HasValue)
        {
            conditions.Add("is_active = @isActive");
            parameters.Add("isActive", request.IsActive.Value);
        }

        parameters.Add("limit", safePageSize);
        parameters.Add("offset", offset);

        var whereClause = $"WHERE {string.Join(" AND ", conditions)}";
        var sql = $"""
            SELECT COUNT(1)
            FROM identity.users
            {whereClause};

            SELECT id, username, nickname, email, avatar, is_active, is_super_admin, created_at
            FROM identity.users
            {whereClause}
            ORDER BY id DESC
            LIMIT @limit OFFSET @offset;
            """;

        await using var connection = (DbConnection)connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var multi = await connection.QueryMultipleAsync(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));

        var total = await multi.ReadSingleAsync<long>();
        var items = (await multi.ReadAsync<UserListItemDto>()).ToList();

        return Result.Success(new PagedResult<UserListItemDto>
        {
            Items = items,
            Total = total,
            PageIndex = safePageIndex,
            PageSize = safePageSize,
        });
    }
}
