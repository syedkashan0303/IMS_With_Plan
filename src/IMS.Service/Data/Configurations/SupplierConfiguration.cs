using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("Suppliers");

        builder.Property(s => s.Code).HasMaxLength(50).IsRequired();
        builder.Property(s => s.Name).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Phone).HasMaxLength(30);
        builder.Property(s => s.Email).HasMaxLength(200);
        builder.Property(s => s.Address).HasMaxLength(500);
        builder.Property(s => s.TaxNo).HasMaxLength(50);
        builder.Property(s => s.Country).HasMaxLength(80).HasDefaultValue("Pakistan").IsRequired();
        builder.Property(s => s.CurrencyCode).HasMaxLength(10).HasDefaultValue("PKR").IsRequired();
        builder.Property(s => s.OpeningBalance).HasPrecision(18, 4);

        builder.HasIndex(s => s.Code)
            .HasDatabaseName("IX_Suppliers_Code")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(s => s.Name).HasDatabaseName("IX_Suppliers_Name");
        builder.HasIndex(s => s.IsActive).HasDatabaseName("IX_Suppliers_IsActive");
    }
}
