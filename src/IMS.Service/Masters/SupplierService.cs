using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>Row of the suppliers grid.</summary>
public sealed record SupplierListItem(
    int Id,
    string Code,
    string Name,
    string Phone,
    string Email,
    string TaxNo,
    int PaymentTermsDays,
    decimal OpeningBalance,
    bool IsActive);

public sealed class SupplierSearchQuery
{
    public string? Search { get; set; }

    public bool? IsActive { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class SupplierSaveRequest
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public string? Address { get; set; }

    public string? TaxNo { get; set; }

    public string Country { get; set; } = CurrencyCatalog.BaseCountry;

    public string CurrencyCode { get; set; } = CurrencyCatalog.BaseCurrency;

    public int PaymentTermsDays { get; set; }

    public decimal OpeningBalance { get; set; }

    public bool IsActive { get; set; } = true;
}

public interface ISupplierService
{
    Task<IPagedList<SupplierListItem>> SearchAsync(SupplierSearchQuery query);

    Task<Supplier?> GetByIdAsync(int id);

    /// <summary>Active suppliers for document dropdowns.</summary>
    Task<IReadOnlyList<Supplier>> GetActiveAsync();

    Task<int> CreateAsync(SupplierSaveRequest request);

    Task UpdateAsync(int id, SupplierSaveRequest request);

    Task DeleteAsync(int id);
}

public class SupplierService : ISupplierService
{
    private readonly AppDbContext _dbContext;

    public SupplierService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<SupplierListItem>> SearchAsync(SupplierSearchQuery query)
    {
        var suppliers = _dbContext.Suppliers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            suppliers = suppliers.Where(s =>
                s.Code.Contains(search) ||
                s.Name.Contains(search) ||
                (s.Phone != null && s.Phone.Contains(search)) ||
                (s.Email != null && s.Email.Contains(search)));
        }

        if (query.IsActive.HasValue)
        {
            suppliers = suppliers.Where(s => s.IsActive == query.IsActive.Value);
        }

        suppliers = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => suppliers.OrderByDescending(s => s.Name),
            ("code", "desc") => suppliers.OrderByDescending(s => s.Code),
            ("paymenttermsdays", "desc") => suppliers
                .OrderByDescending(s => s.PaymentTermsDays)
                .ThenBy(s => s.Code),
            ("paymenttermsdays", _) => suppliers
                .OrderBy(s => s.PaymentTermsDays)
                .ThenBy(s => s.Code),
            ("openingbalance", "asc") => suppliers.OrderBy(s => s.OpeningBalance).ThenBy(s => s.Code),
            ("openingbalance", _) => suppliers.OrderByDescending(s => s.OpeningBalance).ThenBy(s => s.Code),
            ("createdat", "asc") => suppliers.OrderBy(s => s.CreatedAtUtc),
            ("createdat", _) => suppliers.OrderByDescending(s => s.CreatedAtUtc),
            _ => suppliers.OrderBy(s => s.Code)
        };

        var page = await suppliers.ToPagedListAsync(query.PageIndex, query.PageSize);

        var rows = page
            .Select(s => new SupplierListItem(
                s.Id,
                s.Code,
                s.Name,
                s.Phone ?? string.Empty,
                s.Email ?? string.Empty,
                s.TaxNo ?? string.Empty,
                s.PaymentTermsDays,
                s.OpeningBalance,
                s.IsActive))
            .ToList();

        return PagedList<SupplierListItem>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public Task<Supplier?> GetByIdAsync(int id) =>
        _dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == id);

    public async Task<IReadOnlyList<Supplier>> GetActiveAsync() =>
        await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .ToListAsync();

    public async Task<int> CreateAsync(SupplierSaveRequest request)
    {
        var supplier = new Supplier();
        await ApplyAsync(supplier, request, null);

        _dbContext.Suppliers.Add(supplier);
        await _dbContext.SaveChangesAsync();

        return supplier.Id;
    }

    public async Task UpdateAsync(int id, SupplierSaveRequest request)
    {
        var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == id)
                       ?? throw new BusinessException("The supplier was not found.");

        await ApplyAsync(supplier, request, id);
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == id)
                       ?? throw new BusinessException("The supplier was not found.");

        supplier.IsDeleted = true;
        await _dbContext.SaveChangesAsync();
    }

    private async Task ApplyAsync(Supplier supplier, SupplierSaveRequest request, int? currentId)
    {
        var code = PartyValidation.Code(request.Code, "supplier");
        var name = PartyValidation.Name(request.Name, "supplier");

        PartyValidation.PaymentTerms(request.PaymentTermsDays);
        PartyValidation.Amount(request.OpeningBalance, "opening balance");

        var taken = await _dbContext.Suppliers
            .AnyAsync(s => s.Code == code && (!currentId.HasValue || s.Id != currentId.Value));

        if (taken)
        {
            throw new BusinessException($"The supplier code '{code}' is already used.");
        }

        supplier.Code = code;
        supplier.Name = name;
        supplier.Phone = PartyValidation.Phone(request.Phone);
        supplier.Email = PartyValidation.Email(request.Email);
        supplier.Address = PartyValidation.Address(request.Address);
        supplier.TaxNo = PartyValidation.TaxNo(request.TaxNo);
        supplier.Country = string.IsNullOrWhiteSpace(request.Country)
            ? CurrencyCatalog.BaseCountry
            : request.Country.Trim().Length <= 80 ? request.Country.Trim() : request.Country.Trim()[..80];
        supplier.CurrencyCode = string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? CurrencyCatalog.BaseCurrency
            : request.CurrencyCode.Trim().ToUpperInvariant() is var cc && cc.Length <= 10 ? cc : cc[..10];
        supplier.PaymentTermsDays = request.PaymentTermsDays;
        supplier.OpeningBalance = request.OpeningBalance;
        supplier.IsActive = request.IsActive;
    }
}
