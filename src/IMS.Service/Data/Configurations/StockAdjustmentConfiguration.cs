using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    public void Configure(EntityTypeBuilder<StockAdjustment> builder)
    {
        builder.ToTable("StockAdjustments");

        builder.Property(a => a.AdjustmentNo).HasMaxLength(30).IsRequired();
        builder.Property(a => a.Date).HasColumnType("date");
        builder.Property(a => a.Reason).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.TotalValue).HasPrecision(18, 4);
        builder.Property(a => a.Remarks).HasMaxLength(500);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(a => a.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.AdjustmentNo)
            .HasDatabaseName("IX_StockAdjustments_AdjustmentNo")
            .IsUnique();

        builder.HasIndex(a => new { a.Status, a.Date })
            .HasDatabaseName("IX_StockAdjustments_Status_Date");

        builder.HasIndex(a => a.WarehouseId)
            .HasDatabaseName("IX_StockAdjustments_WarehouseId");
    }
}

public class StockAdjustmentLineConfiguration : IEntityTypeConfiguration<StockAdjustmentLine>
{
    public void Configure(EntityTypeBuilder<StockAdjustmentLine> builder)
    {
        builder.ToTable("StockAdjustmentLines");

        builder.Property(l => l.SystemQty).HasPrecision(18, 4);
        builder.Property(l => l.CountedQty).HasPrecision(18, 4);
        builder.Property(l => l.DiffQty).HasPrecision(18, 4);
        builder.Property(l => l.UnitCost).HasPrecision(18, 4);
        builder.Property(l => l.Value).HasPrecision(18, 4);

        builder.HasOne<StockAdjustment>()
            .WithMany(a => a.Lines)
            .HasForeignKey(l => l.AdjustmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(l => l.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.AdjustmentId)
            .HasDatabaseName("IX_StockAdjustmentLines_AdjustmentId");

        builder.HasIndex(l => new { l.ItemId, l.WarehouseId })
            .HasDatabaseName("IX_StockAdjustmentLines_Item_Warehouse");
    }
}
