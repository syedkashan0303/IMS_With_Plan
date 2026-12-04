using IMS.Core.Domain.Auditing;
using IMS.Core.Enums;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Logging;

public sealed class AuditLogQuery
{
    public string? Search { get; set; }

    public string? EntityName { get; set; }

    public AuditAction? Action { get; set; }

    public DateTime? FromUtc { get; set; }

    public DateTime? ToUtc { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;
}

public interface IAuditService
{
    Task<IPagedList<AuditLog>> SearchAsync(AuditLogQuery query);

    Task<IReadOnlyList<string>> GetEntityNamesAsync();
}

/// <summary>
/// The audit log is written by <c>AppDbContext</c>; this service only reads it.
/// </summary>
public class AuditService : IAuditService
{
    private readonly AppDbContext _dbContext;

    public AuditService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<AuditLog>> SearchAsync(AuditLogQuery query)
    {
        var logs = _dbContext.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            logs = logs.Where(l =>
                (l.UserName != null && l.UserName.Contains(search)) ||
                l.EntityName.Contains(search) ||
                l.EntityId.Contains(search));
        }

        if (!string.IsNullOrWhiteSpace(query.EntityName))
        {
            logs = logs.Where(l => l.EntityName == query.EntityName);
        }

        if (query.Action.HasValue)
        {
            logs = logs.Where(l => l.Action == query.Action.Value);
        }

        if (query.FromUtc.HasValue)
        {
            logs = logs.Where(l => l.TimestampUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            logs = logs.Where(l => l.TimestampUtc <= query.ToUtc.Value);
        }

        var filtered = logs.OrderByDescending(l => l.TimestampUtc).ThenByDescending(l => l.Id);

        return await filtered.ToPagedListAsync(query.PageIndex, query.PageSize);
    }

    public async Task<IReadOnlyList<string>> GetEntityNamesAsync() =>
        await _dbContext.AuditLogs
            .AsNoTracking()
            .Select(l => l.EntityName)
            .Distinct()
            .OrderBy(n => n)
            .ToListAsync();
}
