namespace SharedKernel.Application;

/// <summary>
/// 分页查询安全辅助工具
/// </summary>
public static class PaginationHelper
{
    /// <summary>
    /// 使用 64 位整数计算 SQL OFFSET，避免大页码触发 Int32 乘法溢出为负数导致数据库报错
    /// </summary>
    /// <param name="pageIndex">当前页码（从 1 开始）</param>
    /// <param name="pageSize">每页记录数</param>
    /// <returns>64 位安全偏移量</returns>
    public static long CalculateOffset(int pageIndex, int pageSize)
    {
        var safePageIndex = Math.Max(1, pageIndex);
        var safePageSize = Math.Max(1, pageSize);
        return (long)(safePageIndex - 1) * safePageSize;
    }
}
