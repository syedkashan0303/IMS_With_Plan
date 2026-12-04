using IMS.Core.Domain.Masters;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>Row of the item categories grid.</summary>
public sealed record CategoryListItem(int Id, string Name, string ParentName, int ItemsCount);

public sealed class CategorySearchQuery
{
    public string? Search { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IItemCategoryService
{
    Task<IPagedList<CategoryListItem>> SearchAsync(CategorySearchQuery query);

    Task<IReadOnlyList<ItemCategory>> GetAllAsync();

    Task<ItemCategory?> GetByIdAsync(int id);

    Task<int> CreateAsync(string name, int? parentId);

    Task UpdateAsync(int id, string name, int? parentId);

    Task DeleteAsync(int id);
}

public class ItemCategoryService : IItemCategoryService
{
    private const int MaxNameLength = 100;
    private const int MaxDepth = 20;

    private readonly AppDbContext _dbContext;

    public ItemCategoryService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<CategoryListItem>> SearchAsync(CategorySearchQuery query)
    {
        var categories = _dbContext.Set<ItemCategory>().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            categories = categories.Where(c =>
                c.Name.Contains(search) || (c.Parent != null && c.Parent.Name.Contains(search)));
        }

        categories = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => categories.OrderByDescending(c => c.Name),
            ("parentname", "desc") => categories
                .OrderByDescending(c => c.Parent != null ? c.Parent.Name : string.Empty)
                .ThenBy(c => c.Name),
            ("parentname", _) => categories
                .OrderBy(c => c.Parent != null ? c.Parent.Name : string.Empty)
                .ThenBy(c => c.Name),
            ("itemscount", "asc") => categories
                .OrderBy(c => _dbContext.Items.Count(i => i.CategoryId == c.Id))
                .ThenBy(c => c.Name),
            ("itemscount", _) => categories
                .OrderByDescending(c => _dbContext.Items.Count(i => i.CategoryId == c.Id))
                .ThenBy(c => c.Name),
            _ => categories.OrderBy(c => c.Name)
        };

        return await categories
            .Select(c => new CategoryListItem(
                c.Id,
                c.Name,
                c.Parent != null ? c.Parent.Name : string.Empty,
                _dbContext.Items.Count(i => i.CategoryId == c.Id)))
            .ToPagedListAsync(query.PageIndex, query.PageSize);
    }

    public async Task<IReadOnlyList<ItemCategory>> GetAllAsync() =>
        await _dbContext.Set<ItemCategory>()
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync();

    public Task<ItemCategory?> GetByIdAsync(int id) =>
        _dbContext.Set<ItemCategory>().FirstOrDefaultAsync(c => c.Id == id);

    public async Task<int> CreateAsync(string name, int? parentId)
    {
        var normalized = NormalizeName(name);
        await EnsureNameIsAvailableAsync(normalized, null);
        await EnsureParentIsValidAsync(parentId, null);

        var category = new ItemCategory { Name = normalized, ParentId = parentId };
        _dbContext.Set<ItemCategory>().Add(category);
        await _dbContext.SaveChangesAsync();

        return category.Id;
    }

    public async Task UpdateAsync(int id, string name, int? parentId)
    {
        var category = await _dbContext.Set<ItemCategory>().FirstOrDefaultAsync(c => c.Id == id)
                       ?? throw new BusinessException("The category was not found.");

        var normalized = NormalizeName(name);
        await EnsureNameIsAvailableAsync(normalized, id);
        await EnsureParentIsValidAsync(parentId, id);

        category.Name = normalized;
        category.ParentId = parentId;
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var category = await _dbContext.Set<ItemCategory>().FirstOrDefaultAsync(c => c.Id == id)
                       ?? throw new BusinessException("The category was not found.");

        if (await _dbContext.Set<ItemCategory>().AnyAsync(c => c.ParentId == id))
        {
            throw new BusinessException("The category has sub-categories and cannot be deleted.");
        }

        if (await _dbContext.Items.AnyAsync(i => i.CategoryId == id))
        {
            throw new BusinessException("The category is used by items and cannot be deleted.");
        }

        category.IsDeleted = true;
        await _dbContext.SaveChangesAsync();
    }

    private async Task EnsureParentIsValidAsync(int? parentId, int? currentId)
    {
        if (!parentId.HasValue)
        {
            return;
        }

        if (parentId.Value == currentId)
        {
            throw new BusinessException("A category cannot be its own parent.");
        }

        var parent = await _dbContext.Set<ItemCategory>()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == parentId.Value)
            ?? throw new BusinessException("The parent category was not found.");

        // Walk up from the new parent to make sure the category is not placed under its own child.
        var visited = new HashSet<int>();
        for (var depth = 0; depth < MaxDepth; depth++)
        {
            if (currentId.HasValue && parent.Id == currentId.Value)
            {
                throw new BusinessException("The category cannot be moved under one of its own sub-categories.");
            }

            if (!parent.ParentId.HasValue || !visited.Add(parent.Id))
            {
                return;
            }

            var next = await _dbContext.Set<ItemCategory>()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == parent.ParentId.Value);

            if (next is null)
            {
                return;
            }

            parent = next;
        }

        throw new BusinessException("The category hierarchy is too deep.");
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new BusinessException("The category name is required.");
        }

        if (normalized.Length > MaxNameLength)
        {
            throw new BusinessException($"The category name cannot exceed {MaxNameLength} characters.");
        }

        return normalized;
    }

    private async Task EnsureNameIsAvailableAsync(string name, int? currentId)
    {
        var taken = await _dbContext.Set<ItemCategory>()
            .AnyAsync(c => c.Name == name && (!currentId.HasValue || c.Id != currentId.Value));

        if (taken)
        {
            throw new BusinessException($"The category '{name}' already exists.");
        }
    }
}
