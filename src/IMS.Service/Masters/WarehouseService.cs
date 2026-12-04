using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>Row of the warehouses grid.</summary>
public sealed record WarehouseListItem(int Id, string Name, string Type);

public sealed class WarehouseSearchQuery
{
    public string? Search { get; set; }

    public string? Type { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IWarehouseService
{
    Task<IPagedList<WarehouseListItem>> SearchAsync(WarehouseSearchQuery query);

    Task<IReadOnlyList<Warehouse>> GetAllAsync();

    Task<Warehouse?> GetByIdAsync(int id);

    Task<int> CreateAsync(string name, WarehouseType type);

    Task UpdateAsync(int id, string name, WarehouseType type);

    Task DeleteAsync(int id);
}

public class WarehouseService : IWarehouseService
{
    private const int MaxNameLength = 100;

    private readonly AppDbContext _dbContext;

    public WarehouseService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<WarehouseListItem>> SearchAsync(WarehouseSearchQuery query)
    {
        var warehouses = _dbContext.Set<Warehouse>().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            warehouses = warehouses.Where(w => w.Name.Contains(search));
        }

        if (Enum.TryParse<WarehouseType>(query.Type, ignoreCase: true, out var type))
        {
            warehouses = warehouses.Where(w => w.Type == type);
        }

        warehouses = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => warehouses.OrderByDescending(w => w.Name),
            ("type", "desc") => warehouses.OrderByDescending(w => w.Type).ThenBy(w => w.Name),
            ("type", _) => warehouses.OrderBy(w => w.Type).ThenBy(w => w.Name),
            _ => warehouses.OrderBy(w => w.Name)
        };

        var page = await warehouses.ToPagedListAsync(query.PageIndex, query.PageSize);

        var rows = page
            .Select(w => new WarehouseListItem(w.Id, w.Name, w.Type.ToDisplayName()))
            .ToList();

        return PagedList<WarehouseListItem>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public async Task<IReadOnlyList<Warehouse>> GetAllAsync() =>
        await _dbContext.Set<Warehouse>()
            .AsNoTracking()
            .OrderBy(w => w.Name)
            .ToListAsync();

    public Task<Warehouse?> GetByIdAsync(int id) =>
        _dbContext.Set<Warehouse>().FirstOrDefaultAsync(w => w.Id == id);

    public async Task<int> CreateAsync(string name, WarehouseType type)
    {
        var normalized = NormalizeName(name);
        EnsureTypeIsValid(type);
        await EnsureNameIsAvailableAsync(normalized, null);

        var warehouse = new Warehouse { Name = normalized, Type = type };
        _dbContext.Set<Warehouse>().Add(warehouse);
        await _dbContext.SaveChangesAsync();

        return warehouse.Id;
    }

    public async Task UpdateAsync(int id, string name, WarehouseType type)
    {
        var warehouse = await _dbContext.Set<Warehouse>().FirstOrDefaultAsync(w => w.Id == id)
                        ?? throw new BusinessException("The warehouse was not found.");

        var normalized = NormalizeName(name);
        EnsureTypeIsValid(type);
        await EnsureNameIsAvailableAsync(normalized, id);

        warehouse.Name = normalized;
        warehouse.Type = type;
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var warehouse = await _dbContext.Set<Warehouse>().FirstOrDefaultAsync(w => w.Id == id)
                        ?? throw new BusinessException("The warehouse was not found.");

        warehouse.IsDeleted = true;
        await _dbContext.SaveChangesAsync();
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new BusinessException("The warehouse name is required.");
        }

        if (normalized.Length > MaxNameLength)
        {
            throw new BusinessException($"The warehouse name cannot exceed {MaxNameLength} characters.");
        }

        return normalized;
    }

    private static void EnsureTypeIsValid(WarehouseType type)
    {
        if (!Enum.IsDefined(type))
        {
            throw new BusinessException("Select a valid warehouse type.");
        }
    }

    private async Task EnsureNameIsAvailableAsync(string name, int? currentId)
    {
        var taken = await _dbContext.Set<Warehouse>()
            .AnyAsync(w => w.Name == name && (!currentId.HasValue || w.Id != currentId.Value));

        if (taken)
        {
            throw new BusinessException($"The warehouse '{name}' already exists.");
        }
    }
}
