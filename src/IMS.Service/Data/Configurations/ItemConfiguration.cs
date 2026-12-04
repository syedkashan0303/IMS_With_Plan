using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.ToTable("Items");

        builder.Property(i => i.Code).HasMaxLength(50).IsRequired();
        builder.Property(i => i.Name).HasMaxLength(200).IsRequired();
        builder.Property(i => i.ItemType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(i => i.Size).HasMaxLength(50);
        builder.Property(i => i.Color).HasMaxLength(50);
        builder.Property(i => i.Material).HasMaxLength(100);

        builder.Property(i => i.ReorderLevel).HasPrecision(18, 4);
        builder.Property(i => i.ReorderQty).HasPrecision(18, 4);
        builder.Property(i => i.StandardCost).HasPrecision(18, 4);
        builder.Property(i => i.SalePrice).HasPrecision(18, 4);

        builder.HasOne(i => i.Category)
            .WithMany()
            .HasForeignKey(i => i.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.BaseUom)
            .WithMany()
            .HasForeignKey(i => i.BaseUomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.PurchaseUom)
            .WithMany()
            .HasForeignKey(i => i.PurchaseUomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.SalesUom)
            .WithMany()
            .HasForeignKey(i => i.SalesUomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(i => i.UomConversions)
            .WithOne(c => c.Item)
            .HasForeignKey(c => c.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(i => i.Code)
            .HasDatabaseName("IX_Items_Code")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(i => i.Name).HasDatabaseName("IX_Items_Name");
        builder.HasIndex(i => i.CategoryId).HasDatabaseName("IX_Items_CategoryId");
        builder.HasIndex(i => i.IsActive).HasDatabaseName("IX_Items_IsActive");
    }
}
