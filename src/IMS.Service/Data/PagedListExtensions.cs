using IMS.Core.PagedList;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Data;

/// <summary>
/// Database paging helper (kept in the service layer so IMS.Core stays free of EF Core).
/// </summary>
public static class PagedListExtensions
{
    public static async Task<IPagedList<T>> ToPagedListAsync<T>(
        this IQueryable<T> source,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        pageIndex = Math.Max(1, pageIndex);
        pageSize = pageSize <= 0 ? 10 : pageSize;

        var totalCount = await source.CountAsync(cancellationToken);
        var items = await source
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PagedList<T>.FromPage(items, pageIndex, pageSize, totalCount);
    }
}
