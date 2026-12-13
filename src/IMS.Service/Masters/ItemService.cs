using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>One unit conversion entered on the item form.</summary>
public sealed record ItemUomInput(int UomId, decimal FactorToBase);

/// <summary>Row of the items grid.</summary>
public sealed record ItemListItem(
    int Id,
    string Code,
    string Name,
    string ItemType,
    string BaseUom,
    string Category,
    bool IsActive);

/// <summary>Item with the unit conversions loaded for the edit screen.</summary>
public sealed record ItemEditData(Item Item, IReadOnlyList<ItemUom> UomConversions);

public sealed class ItemSearchQuery
{
    public string? Search { get; set; }

    public int? CategoryId { get; set; }

    public string? ItemType { get; set; }

    public bool? OnlyFinished { get; set; }

    public bool? IsActive { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class ItemSaveRequest
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public ItemType ItemType { get; set; } = ItemType.Finished;

    public int? CategoryId { get; set; }

    public int BaseUomId { get; set; }

    public int? PurchaseUomId { get; set; }

    public int? SalesUomId { get; set; }

    public string? Size { get; set; }

    public string? Color { get; set; }

    public string? Material { get; set; }

    public int? Holes { get; set; }

    public decimal ReorderLevel { get; set; }

    public decimal ReorderQty { get; set; }

    public decimal StandardCost { get; set; }

    public decimal SalePrice { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Conversions of the item; the base unit row is added automatically with factor 1.</summary>
    public List<ItemUomInput> UomConversions { get; set; } = new();
}

public interface IItemService
{
    Task<IPagedList<ItemListItem>> SearchAsync(ItemSearchQuery query);

    Task<ItemEditData?> GetForEditAsync(int id);

    Task<int> CreateAsync(ItemSaveRequest request);

    Task UpdateAsync(int id, ItemSaveRequest request);
}

public class ItemService : IItemService
{
    private const int MaxCodeLength = 50;
    private const int MaxNameLength = 200;

    private readonly AppDbContext _dbContext;

    public ItemService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<ItemListItem>> SearchAsync(ItemSearchQuery query)
    {
        var items = _dbContext.Items
            .AsNoTracking()
            .Include(i => i.BaseUom)
            .Include(i => i.Category)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var pattern = $"%{search}%";
            items = items.Where(i =>
                EF.Functions.ILike(i.Code, pattern)
                || EF.Functions.ILike(i.Name, pattern));
        }

        if (query.CategoryId.HasValue)
        {
            var categoryId = query.CategoryId.Value;
            items = items.Where(i => i.CategoryId == categoryId);
        }

        if (query.OnlyFinished.HasValue)
        {
            items = query.OnlyFinished.Value
                ? items.Where(i => i.ItemType == IMS.Core.Enums.ItemType.Finished)
                : items.Where(i => i.ItemType != IMS.Core.Enums.ItemType.Finished);
        }

        if (Enum.TryParse<ItemType>(query.ItemType, ignoreCase: true, out var itemType))
        {
            items = items.Where(i => i.ItemType == itemType);
        }

        if (query.IsActive.HasValue)
        {
            items = items.Where(i => i.IsActive == query.IsActive.Value);
        }

        items = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("code", "desc") => items.OrderByDescending(i => i.Code),
            ("name", "desc") => items.OrderByDescending(i => i.Name),
            ("category", "desc") => items
                .OrderByDescending(i => i.Category != null ? i.Category.Name : string.Empty)
                .ThenBy(i => i.Code),
            ("category", _) => items
                .OrderBy(i => i.Category != null ? i.Category.Name : string.Empty)
                .ThenBy(i => i.Code),
            ("baseuom", "desc") => items
                .OrderByDescending(i => i.BaseUom != null ? i.BaseUom.Name : string.Empty)
                .ThenBy(i => i.Code),
            ("baseuom", _) => items
                .OrderBy(i => i.BaseUom != null ? i.BaseUom.Name : string.Empty)
                .ThenBy(i => i.Code),
            ("itemtype", "desc") => items.OrderByDescending(i => i.ItemType).ThenBy(i => i.Code),
            ("itemtype", _) => items.OrderBy(i => i.ItemType).ThenBy(i => i.Code),
            ("createdat", "asc") => items.OrderBy(i => i.CreatedAtUtc),
            ("createdat", _) => items.OrderByDescending(i => i.CreatedAtUtc),
            _ => items.OrderBy(i => i.Code)
        };

        var page = await items.ToPagedListAsync(query.PageIndex, query.PageSize);

        var rows = page
            .Select(i => new ItemListItem(
                i.Id,
                i.Code,
                i.Name,
                i.ItemType.ToDisplayName(),
                i.BaseUom?.Name ?? string.Empty,
                i.Category?.Name ?? string.Empty,
                i.IsActive))
            .ToList();

        return PagedList<ItemListItem>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public async Task<ItemEditData?> GetForEditAsync(int id)
    {
        var item = await _dbContext.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id);

        if (item is null)
        {
            return null;
        }

        var conversions = await _dbContext.Set<ItemUom>()
            .AsNoTracking()
            .Where(c => c.ItemId == id)
            .OrderBy(c => c.FactorToBase)
            .ToListAsync();

        return new ItemEditData(item, conversions);
    }

    public async Task<int> CreateAsync(ItemSaveRequest request)
    {
        var (code, name) = await ValidateAsync(request, null);

        var item = new Item
        {
            Code = code,
            Name = name,
            ItemType = request.ItemType,
            CategoryId = request.CategoryId,
            BaseUomId = request.BaseUomId,
            PurchaseUomId = request.PurchaseUomId,
            SalesUomId = request.SalesUomId,
            Size = Trimmed(request.Size),
            Color = Trimmed(request.Color),
            Material = Trimmed(request.Material),
            Holes = request.Holes,
            ReorderLevel = request.ReorderLevel,
            ReorderQty = request.ReorderQty,
            StandardCost = request.StandardCost,
            SalePrice = request.SalePrice,
            IsActive = request.IsActive
        };

        foreach (var conversion in NormalizeConversions(request.UomConversions, request.BaseUomId))
        {
            item.UomConversions.Add(new ItemUom
            {
                UomId = conversion.UomId,
                FactorToBase = conversion.FactorToBase
            });
        }

        _dbContext.Items.Add(item);
        await _dbContext.SaveChangesAsync();

        return item.Id;
    }

    public async Task UpdateAsync(int id, ItemSaveRequest request)
    {
        var item = await _dbContext.Items
                       .Include(i => i.UomConversions)
                       .FirstOrDefaultAsync(i => i.Id == id)
                   ?? throw new BusinessException("The item was not found.");

        var (code, name) = await ValidateAsync(request, id);
        var conversions = NormalizeConversions(request.UomConversions, request.BaseUomId);

        item.Code = code;
        item.Name = name;
        item.ItemType = request.ItemType;
        item.CategoryId = request.CategoryId;
        item.BaseUomId = request.BaseUomId;
        item.PurchaseUomId = request.PurchaseUomId;
        item.SalesUomId = request.SalesUomId;
        item.Size = Trimmed(request.Size);
        item.Color = Trimmed(request.Color);
        item.Material = Trimmed(request.Material);
        item.Holes = request.Holes;
        item.ReorderLevel = request.ReorderLevel;
        item.ReorderQty = request.ReorderQty;
        item.StandardCost = request.StandardCost;
        item.SalePrice = request.SalePrice;
        item.IsActive = request.IsActive;

        foreach (var existing in item.UomConversions
                     .Where(c => conversions.All(x => x.UomId != c.UomId))
                     .ToList())
        {
            item.UomConversions.Remove(existing);
            _dbContext.Set<ItemUom>().Remove(existing);
        }

        foreach (var conversion in conversions)
        {
            var existing = item.UomConversions.FirstOrDefault(c => c.UomId == conversion.UomId);

            if (existing is null)
            {
                item.UomConversions.Add(new ItemUom
                {
                    UomId = conversion.UomId,
                    FactorToBase = conversion.FactorToBase
                });
            }
            else
            {
                existing.FactorToBase = conversion.FactorToBase;
            }
        }

        await _dbContext.SaveChangesAsync();
    }

    private async Task<(string Code, string Name)> ValidateAsync(ItemSaveRequest request, int? currentId)
    {
        var code = (request.Code ?? string.Empty).Trim();
        var name = (request.Name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new BusinessException("The item code is required.");
        }

        if (code.Length > MaxCodeLength)
        {
            throw new BusinessException($"The item code cannot exceed {MaxCodeLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException("The item name is required.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new BusinessException($"The item name cannot exceed {MaxNameLength} characters.");
        }

        var codeTaken = await _dbContext.Items
            .AnyAsync(i => i.Code == code && (!currentId.HasValue || i.Id != currentId.Value));

        if (codeTaken)
        {
            throw new BusinessException($"The item code '{code}' is already used.");
        }

        if (!Enum.IsDefined(request.ItemType))
        {
            throw new BusinessException("Select a valid item type.");
        }

        await EnsureUomExistsAsync(request.BaseUomId, "base");
        await EnsureUomExistsAsync(request.PurchaseUomId, "purchase");
        await EnsureUomExistsAsync(request.SalesUomId, "sales");

        if (request.CategoryId.HasValue &&
            !await _dbContext.Set<ItemCategory>().AnyAsync(c => c.Id == request.CategoryId.Value))
        {
            throw new BusinessException("The selected category was not found.");
        }

        if (request.Holes is < 0)
        {
            throw new BusinessException("The number of holes cannot be negative.");
        }

        if (request.ReorderLevel < 0 || request.ReorderQty < 0 || request.StandardCost < 0 || request.SalePrice < 0)
        {
            throw new BusinessException("Reorder levels, costs and prices cannot be negative.");
        }

        EntryLimits.Qty(request.ReorderLevel, "Reorder level");
        EntryLimits.Qty(request.ReorderQty, "Reorder quantity");
        EntryLimits.UnitPrice(request.StandardCost, "Standard cost");
        EntryLimits.UnitPrice(request.SalePrice, "Sale price");

        return (code, name);
    }

    private async Task EnsureUomExistsAsync(int? uomId, string label)
    {
        if (!uomId.HasValue)
        {
            return;
        }

        if (!await _dbContext.Set<UnitOfMeasure>().AnyAsync(u => u.Id == uomId.Value))
        {
            throw new BusinessException($"The selected {label} unit of measure was not found.");
        }
    }

    private static List<ItemUomInput> NormalizeConversions(
        IEnumerable<ItemUomInput>? rows,
        int baseUomId)
    {
        var result = new List<ItemUomInput>();

        foreach (var row in rows ?? Enumerable.Empty<ItemUomInput>())
        {
            if (row.UomId <= 0)
            {
                continue;
            }

            if (result.Any(r => r.UomId == row.UomId))
            {
                throw new BusinessException("Each unit of measure can only be added once to an item.");
            }

            if (row.UomId == baseUomId)
            {
                // The base unit always converts with factor 1; any entered value is ignored.
                result.Add(new ItemUomInput(row.UomId, 1m));
                continue;
            }

            if (row.FactorToBase <= 0)
            {
                throw new BusinessException("Conversion factors must be greater than zero.");
            }

            EntryLimits.Factor(row.FactorToBase);

            result.Add(row);
        }

        if (result.All(r => r.UomId != baseUomId))
        {
            result.Insert(0, new ItemUomInput(baseUomId, 1m));
        }

        return result;
    }

    private static string? Trimmed(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
