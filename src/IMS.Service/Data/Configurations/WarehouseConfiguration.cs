using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("Warehouses");

        builder.Property(w => w.Name).HasMaxLength(100).IsRequired();
        builder.Property(w => w.Type).HasConversion<string>().HasMaxLength(30).IsRequired();

        builder.HasIndex(w => w.Name)
            .HasDatabaseName("IX_Warehouses_Name")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");
    }
}
