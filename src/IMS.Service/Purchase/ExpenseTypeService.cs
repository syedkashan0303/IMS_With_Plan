using IMS.Core.Domain.Purchase;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Purchase;

public sealed record ExpenseTypeOption(int Id, string Name, string? Description);

public interface IExpenseTypeService
{
    Task<IReadOnlyList<ExpenseTypeOption>> GetActiveAsync(CancellationToken cancellationToken = default);

    Task<ExpenseTypeOption> CreateAsync(string name, string? description = null, CancellationToken cancellationToken = default);
}

public class ExpenseTypeService : IExpenseTypeService
{
    private readonly AppDbContext _dbContext;

    public ExpenseTypeService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<ExpenseTypeOption>> GetActiveAsync(CancellationToken cancellationToken = default) =>
        await _dbContext.ExpenseTypes
            .AsNoTracking()
            .Where(e => e.IsActive)
            .OrderBy(e => e.Name)
            .Select(e => new ExpenseTypeOption(e.Id, e.Name, e.Description))
            .ToListAsync(cancellationToken);

    public async Task<ExpenseTypeOption> CreateAsync(
        string name,
        string? description = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = (name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new BusinessException("Expense type name is required.");
        }

        if (normalized.Length > 100)
        {
            throw new BusinessException("Expense type name cannot exceed 100 characters.");
        }

        var exists = await _dbContext.ExpenseTypes
            .AnyAsync(e => e.Name.ToLower() == normalized.ToLower(), cancellationToken);

        if (exists)
        {
            throw new BusinessException($"Expense type '{normalized}' already exists.");
        }

        var trimmedDesc = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim().Length <= 300
                ? description.Trim()
                : description.Trim()[..300];

        var entity = new ExpenseType
        {
            Name = normalized,
            Description = trimmedDesc,
            IsActive = true
        };

        _dbContext.ExpenseTypes.Add(entity);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new ExpenseTypeOption(entity.Id, entity.Name, entity.Description);
    }
}
