using IMS.Core.Exceptions;
using IMS.Service.Data;
using IMS.Service.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Tests;

public class MasterImportTests
{
    [Fact]
    public void Conversions_are_read_from_the_sheet_cell()
    {
        var conversions = ImportCells.ParseConversions("Dozen=12; gross = 144;Carton=14400");

        Assert.Equal(3, conversions.Count);
        Assert.Equal("Dozen", conversions[0].UnitName);
        Assert.Equal(12m, conversions[0].Factor);
        Assert.Equal("gross", conversions[1].UnitName);
        Assert.Equal(144m, conversions[1].Factor);
        Assert.Equal(14400m, conversions[2].Factor);

        Assert.Empty(ImportCells.ParseConversions(null));
        Assert.Empty(ImportCells.ParseConversions("  "));
    }

    [Theory]
    [InlineData("Gross")]
    [InlineData("Gross=abc")]
    [InlineData("Gross=0")]
    [InlineData("=144")]
    public void Invalid_conversions_are_rejected(string text)
    {
        Assert.Throws<BusinessException>(() => ImportCells.ParseConversions(text));
    }

    [Fact]
    public void A_unit_cannot_appear_twice_in_the_conversions()
    {
        var exception = Assert.Throws<BusinessException>(
            () => ImportCells.ParseConversions("Gross=144; gross=12"));

        Assert.Contains("more than once", exception.Message);
    }

    [Theory]
    [InlineData("yes", true)]
    [InlineData("No", false)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("", true)]
    public void Active_flags_are_parsed(string text, bool expected)
    {
        Assert.Equal(expected, ImportCells.ParseActive(text, fallback: true));
    }

    [Fact]
    public void An_unknown_active_flag_is_rejected()
    {
        Assert.Throws<BusinessException>(() => ImportCells.ParseActive("maybe", fallback: true));
    }

    [Fact]
    public void Party_fields_are_validated()
    {
        Assert.Equal("SUP-1", PartyValidation.Code("  SUP-1  ", "supplier"));
        Assert.Equal("Karachi Works", PartyValidation.Name("Karachi Works", "supplier"));
        Assert.Null(PartyValidation.Phone("   "));
        Assert.Null(PartyValidation.Email(string.Empty));

        Assert.Equal("buyer@store.test", PartyValidation.Email(" buyer@store.test "));

        Assert.Throws<BusinessException>(() => PartyValidation.Code("  ", "customer"));
        Assert.Throws<BusinessException>(() => PartyValidation.Name(new string('x', 201), "customer"));
        Assert.Throws<BusinessException>(() => PartyValidation.Email("buyer.storage"));
        Assert.Throws<BusinessException>(() => PartyValidation.Email("two@@store.test"));
        Assert.Throws<BusinessException>(() => PartyValidation.PaymentTerms(-1));
        Assert.Throws<BusinessException>(() => PartyValidation.PaymentTerms(366));
        Assert.Throws<BusinessException>(() => PartyValidation.Amount(-0.01m, "credit limit"));

        PartyValidation.PaymentTerms(365);
        PartyValidation.Amount(0m, "opening balance");
    }

    [Fact]
    public async Task Suppliers_are_created_and_codes_stay_unique()
    {
        await using var provider = TestServices.Build();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = new SupplierService(db);

        var id = await service.CreateAsync(new SupplierSaveRequest
        {
            Code = "SUP-001",
            Name = "Karachi Plastic Works",
            Phone = "0300-1234567",
            Email = "accounts@plasticworks.test",
            TaxNo = "1234567-8",
            PaymentTermsDays = 30,
            OpeningBalance = 25000m
        });

        var saved = await db.Suppliers.SingleAsync(s => s.Id == id);
        Assert.Equal(30, saved.PaymentTermsDays);
        Assert.Equal(25000m, saved.OpeningBalance);
        Assert.True(saved.IsActive);

        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(new SupplierSaveRequest
        {
            Code = "SUP-001",
            Name = "Duplicate supplier"
        }));

        await Assert.ThrowsAsync<BusinessException>(() => service.UpdateAsync(id, new SupplierSaveRequest
        {
            Code = "SUP-001",
            Name = "Bad terms",
            PaymentTermsDays = 400
        }));
    }

    [Fact]
    public async Task Customers_keep_credit_limit_and_can_be_deleted()
    {
        await using var provider = TestServices.Build();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = new CustomerService(db);

        var id = await service.CreateAsync(new CustomerSaveRequest
        {
            Code = "CUS-001",
            Name = "Fancy Store Lahore",
            PaymentTermsDays = 15,
            CreditLimit = 100000m,
            OpeningBalance = 5000m
        });

        var saved = await db.Customers.SingleAsync(c => c.Id == id);
        Assert.Equal(100000m, saved.CreditLimit);
        Assert.Equal(5000m, saved.OpeningBalance);

        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(new CustomerSaveRequest
        {
            Code = "CUS-002",
            Name = "Negative limit",
            CreditLimit = -1m
        }));

        await service.DeleteAsync(id);
        Assert.False(await db.Customers.AnyAsync(c => c.Id == id));
    }
}
