namespace Chakra.BuildingBlocks.Core.Application.Pagination;

/// <summary>
/// Safe pagination calculation helpers.
/// </summary>
public static class PaginationHelper
{
    /// <summary>
    /// Calculates SQL OFFSET using 64-bit arithmetic to prevent <see cref="int"/> overflow on large page numbers.
    /// </summary>
    /// <param name="pageIndex">1-based page index.</param>
    /// <param name="pageSize">Items per page.</param>
    /// <returns>Non-negative 64-bit offset.</returns>
    public static long CalculateOffset(int pageIndex, int pageSize)
    {
        var safePageIndex = Math.Max(1, pageIndex);
        var safePageSize = Math.Max(1, pageSize);
        return (long)(safePageIndex - 1) * safePageSize;
    }
}
