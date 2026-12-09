using IMS.Core.Domain.Masters;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>Row of the units of measure grid.</summary>
public sealed record UomListItem(int Id, string Name, int ItemsCount);

/// <summary>Result of converting a quantity between two units of one item.</summary>
public sealed record UomConversionResult(
    int ItemId,
    int FromUomId,
    int ToUomId,
    decimal Quantity,
    decimal BaseQuantity,
    decimal ConvertedQuantity,
    decimal FromFactorToBase,
    decimal ToFactorToBase);

public sealed class UomSearchQuery
{
    public string? Search { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IUomService
{
    Task<IPagedList<UomListItem>> SearchAsync(UomSearchQuery query);

    Task<IReadOnlyList<UnitOfMeasure>> GetAllAsync();

    Task<UnitOfMeasure?> GetByIdAsync(int id);

    Task<int> CreateAsync(string name);

    Task UpdateAsync(int id, string name);

    Task DeleteAsync(int id);

    /// <summary>Factor of one unit of the item into the item base unit (the base unit is always 1).</summary>
    Task<decimal> GetFactorToBaseAsync(int itemId, int uomId);

    /// <summary>Converts <paramref name="quantity"/> of one unit into another unit of the same item.</summary>
    Task<UomConversionResult> ConvertAsync(int itemId, int fromUomId, int toUomId, decimal quantity);
}

public class UomService : IUomService
{
    private const int MaxNameLength = 50;

    private readonly AppDbContext _dbContext;

    public UomService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<UomListItem>> SearchAsync(UomSearchQuery query)
    {
        var uoms = _dbContext.Set<UnitOfMeasure>().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            uoms = uoms.Where(u => u.Name.Contains(search));
        }

        uoms = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => uoms.OrderByDescending(u => u.Name),
            ("itemscount", "asc") => uoms
                .OrderBy(u => _dbContext.Items.Count(i => i.BaseUomId == u.Id))
                .ThenBy(u => u.Name),
            ("itemscount", _) => uoms
                .OrderByDescending(u => _dbContext.Items.Count(i => i.BaseUomId == u.Id))
                .ThenBy(u => u.Name),
            _ => uoms.OrderBy(u => u.Name)
        };

        return await uoms
            .Select(u => new UomListItem(
                u.Id,
                u.Name,
                _dbContext.Items.Count(i => i.BaseUomId == u.Id)))
            .ToPagedListAsync(query.PageIndex, query.PageSize);
    }

    public async Task<IReadOnlyList<UnitOfMeasure>> GetAllAsync() =>
        await _dbContext.Set<UnitOfMeasure>()
            .AsNoTracking()
            .OrderBy(u => u.Name)
            .ToListAsync();

    public Task<UnitOfMeasure?> GetByIdAsync(int id) =>
        _dbContext.Set<UnitOfMeasure>().FirstOrDefaultAsync(u => u.Id == id);

    public async Task<int> CreateAsync(string name)
    {
        var normalized = NormalizeName(name);
        await EnsureNameIsAvailableAsync(normalized, null);

        var uom = new UnitOfMeasure { Name = normalized };
        _dbContext.Set<UnitOfMeasure>().Add(uom);
        await _dbContext.SaveChangesAsync();

        return uom.Id;
    }

    public async Task UpdateAsync(int id, string name)
    {
        var uom = await _dbContext.Set<UnitOfMeasure>().FirstOrDefaultAsync(u => u.Id == id)
                  ?? throw new BusinessException("The unit of measure was not found.");

        var normalized = NormalizeName(name);
        await EnsureNameIsAvailableAsync(normalized, id);

        uom.Name = normalized;
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var uom = await _dbContext.Set<UnitOfMeasure>().FirstOrDefaultAsync(u => u.Id == id)
                  ?? throw new BusinessException("The unit of measure was not found.");

        var usedByItems = await _dbContext.Items.AnyAsync(i =>
            i.BaseUomId == id || i.PurchaseUomId == id || i.SalesUomId == id);

        var usedByConversions = await _dbContext.Set<ItemUom>().AnyAsync(c => c.UomId == id);

        if (usedByItems || usedByConversions)
        {
            throw new BusinessException("The unit of measure is used by items and cannot be deleted.");
        }

        uom.IsDeleted = true;
        await _dbContext.SaveChangesAsync();
    }

    public async Task<decimal> GetFactorToBaseAsync(int itemId, int uomId)
    {
        var item = await _dbContext.Items
                       .AsNoTracking()
                       .Include(i => i.UomConversions)
                       .FirstOrDefaultAsync(i => i.Id == itemId)
                   ?? throw new BusinessException("The item was not found.");

        if (uomId == item.BaseUomId)
        {
            return 1m;
        }

        var conversion = item.UomConversions.FirstOrDefault(c => c.UomId == uomId)
                         ?? throw new BusinessException(
                             $"The item '{item.Code}' has no conversion for the selected unit.");

        if (conversion.FactorToBase <= 0)
        {
            throw new BusinessException(
                $"The conversion factor of the item '{item.Code}' must be greater than zero.");
        }

        return conversion.FactorToBase;
    }

    public async Task<UomConversionResult> ConvertAsync(int itemId, int fromUomId, int toUomId, decimal quantity)
    {
        if (quantity < 0)
        {
            throw new BusinessException("The quantity cannot be negative.");
        }

        EntryLimits.Qty(quantity, "The quantity");

        var fromFactor = await GetFactorToBaseAsync(itemId, fromUomId);
        var toFactor = await GetFactorToBaseAsync(itemId, toUomId);

        var baseQuantity = quantity * fromFactor;
        var converted = Math.Round(baseQuantity / toFactor, 4, MidpointRounding.AwayFromZero);

        return new UomConversionResult(
            itemId,
            fromUomId,
            toUomId,
            quantity,
            baseQuantity,
            converted,
            fromFactor,
            toFactor);
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new BusinessException("The unit name is required.");
        }

        if (normalized.Length > MaxNameLength)
        {
            throw new BusinessException($"The unit name cannot exceed {MaxNameLength} characters.");
        }

        return normalized;
    }

    private async Task EnsureNameIsAvailableAsync(string name, int? currentId)
    {
        var taken = await _dbContext.Set<UnitOfMeasure>()
            .AnyAsync(u => u.Name == name && (!currentId.HasValue || u.Id != currentId.Value));

        if (taken)
        {
            throw new BusinessException($"The unit '{name}' already exists.");
        }
    }
}
