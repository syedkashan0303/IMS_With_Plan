using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>Row of the customers grid.</summary>
public sealed record CustomerListItem(
    int Id,
    string Code,
    string Name,
    string Phone,
    string Email,
    int PaymentTermsDays,
    decimal CreditLimit,
    decimal OpeningBalance,
    bool IsActive);

public sealed class CustomerSearchQuery
{
    public string? Search { get; set; }

    public bool? IsActive { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class CustomerSaveRequest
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

    public decimal CreditLimit { get; set; }

    public decimal OpeningBalance { get; set; }

    public bool IsActive { get; set; } = true;
}

public interface ICustomerService
{
    Task<IPagedList<CustomerListItem>> SearchAsync(CustomerSearchQuery query);

    Task<Customer?> GetByIdAsync(int id);

    Task<int> CreateAsync(CustomerSaveRequest request);

    Task UpdateAsync(int id, CustomerSaveRequest request);

    Task DeleteAsync(int id);
}

public class CustomerService : ICustomerService
{
    private readonly AppDbContext _dbContext;

    public CustomerService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<CustomerListItem>> SearchAsync(CustomerSearchQuery query)
    {
        var customers = _dbContext.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            customers = customers.Where(c =>
                c.Code.Contains(search) ||
                c.Name.Contains(search) ||
                (c.Phone != null && c.Phone.Contains(search)) ||
                (c.Email != null && c.Email.Contains(search)));
        }

        if (query.IsActive.HasValue)
        {
            customers = customers.Where(c => c.IsActive == query.IsActive.Value);
        }

        customers = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => customers.OrderByDescending(c => c.Name),
            ("code", "desc") => customers.OrderByDescending(c => c.Code),
            ("paymenttermsdays", "desc") => customers
                .OrderByDescending(c => c.PaymentTermsDays)
                .ThenBy(c => c.Code),
            ("paymenttermsdays", _) => customers
                .OrderBy(c => c.PaymentTermsDays)
                .ThenBy(c => c.Code),
            ("creditlimit", "desc") => customers.OrderByDescending(c => c.CreditLimit).ThenBy(c => c.Code),
            ("creditlimit", _) => customers.OrderBy(c => c.CreditLimit).ThenBy(c => c.Code),
            ("openingbalance", "asc") => customers.OrderBy(c => c.OpeningBalance).ThenBy(c => c.Code),
            ("openingbalance", _) => customers.OrderByDescending(c => c.OpeningBalance).ThenBy(c => c.Code),
            ("createdat", "asc") => customers.OrderBy(c => c.CreatedAtUtc),
            ("createdat", _) => customers.OrderByDescending(c => c.CreatedAtUtc),
            _ => customers.OrderBy(c => c.Code)
        };

        var page = await customers.ToPagedListAsync(query.PageIndex, query.PageSize);

        var rows = page
            .Select(c => new CustomerListItem(
                c.Id,
                c.Code,
                c.Name,
                c.Phone ?? string.Empty,
                c.Email ?? string.Empty,
                c.PaymentTermsDays,
                c.CreditLimit,
                c.OpeningBalance,
                c.IsActive))
            .ToList();

        return PagedList<CustomerListItem>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public Task<Customer?> GetByIdAsync(int id) =>
        _dbContext.Customers.FirstOrDefaultAsync(c => c.Id == id);

    public async Task<int> CreateAsync(CustomerSaveRequest request)
    {
        var customer = new Customer();
        await ApplyAsync(customer, request, null);

        _dbContext.Customers.Add(customer);
        await _dbContext.SaveChangesAsync();

        return customer.Id;
    }

    public async Task UpdateAsync(int id, CustomerSaveRequest request)
    {
        var customer = await _dbContext.Customers.FirstOrDefaultAsync(c => c.Id == id)
                       ?? throw new BusinessException("The customer was not found.");

        await ApplyAsync(customer, request, id);
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var customer = await _dbContext.Customers.FirstOrDefaultAsync(c => c.Id == id)
                       ?? throw new BusinessException("The customer was not found.");

        customer.IsDeleted = true;
        await _dbContext.SaveChangesAsync();
    }

    private async Task ApplyAsync(Customer customer, CustomerSaveRequest request, int? currentId)
    {
        var code = PartyValidation.Code(request.Code, "customer");
        var name = PartyValidation.Name(request.Name, "customer");

        PartyValidation.PaymentTerms(request.PaymentTermsDays);
        PartyValidation.Amount(request.CreditLimit, "credit limit");
        PartyValidation.Amount(request.OpeningBalance, "opening balance");

        var taken = await _dbContext.Customers
            .AnyAsync(c => c.Code == code && (!currentId.HasValue || c.Id != currentId.Value));

        if (taken)
        {
            throw new BusinessException($"The customer code '{code}' is already used.");
        }

        customer.Code = code;
        customer.Name = name;
        customer.Phone = PartyValidation.Phone(request.Phone);
        customer.Email = PartyValidation.Email(request.Email);
        customer.Address = PartyValidation.Address(request.Address);
        customer.TaxNo = PartyValidation.TaxNo(request.TaxNo);
        customer.Country = string.IsNullOrWhiteSpace(request.Country)
            ? CurrencyCatalog.BaseCountry
            : request.Country.Trim().Length <= 80 ? request.Country.Trim() : request.Country.Trim()[..80];
        customer.CurrencyCode = string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? CurrencyCatalog.BaseCurrency
            : request.CurrencyCode.Trim().ToUpperInvariant() is var cc && cc.Length <= 10 ? cc : cc[..10];
        customer.PaymentTermsDays = request.PaymentTermsDays;
        customer.CreditLimit = request.CreditLimit;
        customer.OpeningBalance = request.OpeningBalance;
        customer.IsActive = request.IsActive;
    }
}
