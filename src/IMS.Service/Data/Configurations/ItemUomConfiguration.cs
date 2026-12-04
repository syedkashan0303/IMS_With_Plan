using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class ItemUomConfiguration : IEntityTypeConfiguration<ItemUom>
{
    public void Configure(EntityTypeBuilder<ItemUom> builder)
    {
        builder.ToTable("ItemUoms");

        builder.Property(c => c.FactorToBase).HasPrecision(18, 4);

        builder.HasOne(c => c.Uom)
            .WithMany()
            .HasForeignKey(c => c.UomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.ItemId, c.UomId })
            .HasDatabaseName("IX_ItemUoms_ItemId_UomId")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(c => c.UomId).HasDatabaseName("IX_ItemUoms_UomId");
    }
}
