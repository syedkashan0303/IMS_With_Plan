namespace IMS.Core.PagedList;

/// <summary>Result of a paged query.</summary>
public interface IPagedList<T> : IList<T>
{
    int PageIndex { get; }

    int PageSize { get; }

    int TotalCount { get; }

    int TotalPages { get; }

    bool HasPreviousPage { get; }

    bool HasNextPage { get; }
}

/// <summary>A page of results plus the total number of matching rows.</summary>
public class PagedList<T> : List<T>, IPagedList<T>
{
    public PagedList()
    {
    }

    /// <summary>Pages an in-memory source (the total count is the source count).</summary>
    public PagedList(IEnumerable<T> source, int pageIndex, int pageSize)
    {
        PageIndex = Math.Max(1, pageIndex);
        PageSize = pageSize <= 0 ? 10 : pageSize;
        var list = source as IList<T> ?? source.ToList();
        TotalCount = list.Count;
        AddRange(list.Skip((PageIndex - 1) * PageSize).Take(PageSize));
    }

    /// <summary>Builds a page from already materialized items plus the total row count.</summary>
    public PagedList(IEnumerable<T> page, int pageIndex, int pageSize, int totalCount)
    {
        PageIndex = Math.Max(1, pageIndex);
        PageSize = pageSize <= 0 ? 10 : pageSize;
        TotalCount = totalCount;
        AddRange(page);
    }

    public int PageIndex { get; }

    public int PageSize { get; }

    public int TotalCount { get; }

    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPreviousPage => PageIndex > 1;

    public bool HasNextPage => PageIndex < TotalPages;

    public static IPagedList<T> FromPage(IEnumerable<T> items, int pageIndex, int pageSize, int totalCount) =>
        new PagedList<T>(items, pageIndex, pageSize, totalCount);
}
