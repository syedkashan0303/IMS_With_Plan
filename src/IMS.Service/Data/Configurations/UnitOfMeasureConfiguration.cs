using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        builder.ToTable("UnitsOfMeasure");

        builder.Property(u => u.Name).HasMaxLength(50).IsRequired();

        builder.HasIndex(u => u.Name)
            .HasDatabaseName("IX_UnitsOfMeasure_Name")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(u => u.IsDeleted).HasDatabaseName("IX_UnitsOfMeasure_IsDeleted");
    }
}
