namespace Chakra.BuildingBlocks.Core.Application.Pagination;

/// <summary>
/// Standardized paginated query result.
/// </summary>
/// <typeparam name="T">Item type.</typeparam>
public class PagedResult<T>
{
    /// <summary>
    /// Items on the current page.
    /// </summary>
    public List<T> Items { get; set; } = [];

    /// <summary>
    /// Total matching record count.
    /// </summary>
    public long Total { get; set; }

    /// <summary>
    /// 1-based current page index.
    /// </summary>
    public int PageIndex { get; set; }

    /// <summary>
    /// Maximum items per page.
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    /// Total page count.
    /// </summary>
    public long TotalPages => PageSize > 0 ? (long)Math.Ceiling((double)Total / PageSize) : 0;

    /// <summary>
    /// Whether a previous page exists.
    /// </summary>
    public bool HasPreviousPage => PageIndex > 1;

    /// <summary>
    /// Whether a next page exists.
    /// </summary>
    public bool HasNextPage => PageIndex < TotalPages;
}
