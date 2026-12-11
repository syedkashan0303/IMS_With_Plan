using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.Property(c => c.Code).HasMaxLength(50).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Phone).HasMaxLength(30);
        builder.Property(c => c.Email).HasMaxLength(200);
        builder.Property(c => c.Address).HasMaxLength(500);
        builder.Property(c => c.TaxNo).HasMaxLength(50);
        builder.Property(c => c.Country).HasMaxLength(80).HasDefaultValue("Pakistan").IsRequired();
        builder.Property(c => c.CurrencyCode).HasMaxLength(10).HasDefaultValue("PKR").IsRequired();
        builder.Property(c => c.CreditLimit).HasPrecision(18, 4);
        builder.Property(c => c.OpeningBalance).HasPrecision(18, 4);

        builder.HasIndex(c => c.Code)
            .HasDatabaseName("IX_Customers_Code")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(c => c.Name).HasDatabaseName("IX_Customers_Name");
        builder.HasIndex(c => c.IsActive).HasDatabaseName("IX_Customers_IsActive");
    }
}
