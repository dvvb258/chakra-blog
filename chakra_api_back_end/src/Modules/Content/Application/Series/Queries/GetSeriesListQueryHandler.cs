using Content.Application.Common;
using Content.Application.Series.DTOs;
using Content.Domain.Enums;
using Dapper;
using SharedKernel.Application;
using SharedKernel.Application.CQRS;

namespace Content.Application.Series.Queries;

/// <summary>
/// 获取系列列表查询处理器
/// </summary>
public sealed class GetSeriesListQueryHandler : IQueryHandler<GetSeriesListQuery, PagedResult<SeriesListItemDto>>
{
    private readonly IContentDbConnectionFactory _connectionFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetSeriesListQueryHandler"/> class.
    /// </summary>
    /// <param name="connectionFactory">数据库连接工厂</param>
    public GetSeriesListQueryHandler(IContentDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<PagedResult<SeriesListItemDto>> Handle(GetSeriesListQuery request, CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();

        var conditions = new List<string> { "is_del = false" };

        if (!string.IsNullOrWhiteSpace(request.Keyword))
            conditions.Add("name ILIKE @Keyword");

        if (!string.IsNullOrWhiteSpace(request.Author))
            conditions.Add("author = @Author");

        var whereClause = "WHERE " + string.Join(" AND ", conditions);

        var articleCountCondition = request.OnlyPublished
            ? "series_id = s.id AND is_del = false AND status = @PublishedStatus"
            : "series_id = s.id AND is_del = false";

        var countSql = $"SELECT COUNT(*) FROM series {whereClause}";
        var dataSql = $"""
            SELECT id, name, description, cover_url, theme, author, created_at, updated_at, version,
                   (SELECT COUNT(*) FROM articles WHERE {articleCountCondition}) AS article_count
            FROM series s
            {whereClause}
            ORDER BY created_at DESC, id DESC
            LIMIT @PageSize OFFSET @Offset
            """;

        var batchSql = $"""
            {countSql};

            {dataSql};
            """;

        var parameters = new
        {
            Keyword = $"%{request.Keyword}%",
            Author = request.Author,
            PublishedStatus = (int)ArticleStatus.Published,
            Offset = PaginationHelper.CalculateOffset(request.PageIndex, request.PageSize),
            PageSize = request.PageSize
        };

        using var multi = await connection.QueryMultipleAsync(
            new CommandDefinition(batchSql, parameters, cancellationToken: cancellationToken));

        var total = await multi.ReadFirstAsync<int>();
        var items = (await multi.ReadAsync<SeriesListItemDto>()).ToList();

        return new PagedResult<SeriesListItemDto>
        {
            Items = items,
            Total = total,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize
        };
    }
}
