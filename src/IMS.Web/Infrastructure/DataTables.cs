namespace IMS.Web.Infrastructure;

/// <summary>
/// DataTables server-side request. Only the parts the application needs are read from the form.
/// </summary>
public sealed class DataTableRequest
{
    public int Draw { get; init; }

    public int Start { get; init; }

    public int Length { get; init; } = 10;

    public string? SearchValue { get; init; }

    public IReadOnlyList<string?> ColumnData { get; init; } = Array.Empty<string?>();

    public int OrderColumnIndex { get; init; }

    public string? OrderDirection { get; init; }

    public int PageIndex => (Start / Math.Max(1, Length)) + 1;

    public int PageSize => Length is <= 0 or > 500 ? 10 : Length;

    public string? SortColumn =>
        OrderColumnIndex >= 0 && OrderColumnIndex < ColumnData.Count ? ColumnData[OrderColumnIndex] : null;

    public string SortDirection =>
        string.Equals(OrderDirection, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";

    public static DataTableRequest FromRequest(HttpRequest request)
    {
        if (!request.HasFormContentType)
        {
            return new DataTableRequest();
        }

        var form = request.Form;

        int ReadInt(string key, int fallback)
        {
            return int.TryParse(form[key].ToString(), out var value) ? value : fallback;
        }

        var columns = new List<string?>();
        for (var i = 0; ; i++)
        {
            var key = $"columns[{i}][data]";
            if (!form.ContainsKey(key))
            {
                break;
            }

            columns.Add(form[key].ToString());
        }

        var searchValue = form["search[value]"].ToString();
        if (string.IsNullOrWhiteSpace(searchValue))
        {
            searchValue = form["search"].ToString();
        }

        return new DataTableRequest
        {
            Draw = ReadInt("draw", 1),
            Start = ReadInt("start", 0),
            Length = ReadInt("length", 10),
            SearchValue = searchValue,
            ColumnData = columns,
            OrderColumnIndex = ReadInt("order[0][column]", -1),
            OrderDirection = form["order[0][dir]"].ToString()
        };
    }
}

/// <summary>Shape expected by DataTables (recordsTotal / recordsFiltered / data).</summary>
public sealed class DataTableResponse<T>
{
    public int Draw { get; init; }

    public int RecordsTotal { get; init; }

    public int RecordsFiltered { get; init; }

    public IReadOnlyList<T> Data { get; init; } = Array.Empty<T>();

    public static DataTableResponse<T> Create(int draw, int totalCount, IReadOnlyList<T> data) => new()
    {
        Draw = draw,
        RecordsTotal = totalCount,
        RecordsFiltered = totalCount,
        Data = data
    };
}
