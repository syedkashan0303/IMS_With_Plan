using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Purchase;
using IMS.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("GoodsReceipts");

        builder.Property(g => g.GrnNo).HasMaxLength(30).IsRequired();
        builder.Property(g => g.ReceiptDate).HasColumnType("date");
        builder.Property(g => g.SupplierInvoiceNo).HasMaxLength(50);
        builder.Property(g => g.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(g => g.OrderScope).HasConversion<string>().HasMaxLength(20).HasDefaultValue(TradeScope.National).IsRequired();
        builder.Property(g => g.Country).HasMaxLength(80).HasDefaultValue("Pakistan").IsRequired();
        builder.Property(g => g.CurrencyCode).HasMaxLength(10).HasDefaultValue("PKR").IsRequired();
        builder.Property(g => g.OtherCharges).HasPrecision(18, 4);
        builder.Property(g => g.SubTotal).HasPrecision(18, 2);
        builder.Property(g => g.TaxTotal).HasPrecision(18, 2);
        builder.Property(g => g.Total).HasPrecision(18, 2);
        builder.Property(g => g.TotalFc).HasPrecision(18, 2);
        builder.Property(g => g.PaidAmount).HasPrecision(18, 2);
        builder.Property(g => g.Remarks).HasMaxLength(500);

        builder.HasOne(g => g.Po)
            .WithMany()
            .HasForeignKey(g => g.PoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(g => g.Supplier)
            .WithMany()
            .HasForeignKey(g => g.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(g => g.Warehouse)
            .WithMany()
            .HasForeignKey(g => g.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(g => g.Lines)
            .WithOne(l => l.Grn)
            .HasForeignKey(l => l.GrnId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(g => g.Expenses)
            .WithOne(e => e.Grn)
            .HasForeignKey(e => e.GrnId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(g => g.GrnNo)
            .HasDatabaseName("IX_GoodsReceipts_GrnNo")
            .IsUnique();

        builder.HasIndex(g => new { g.Status, g.ReceiptDate })
            .HasDatabaseName("IX_GoodsReceipts_Status_Date");

        builder.HasIndex(g => g.SupplierId)
            .HasDatabaseName("IX_GoodsReceipts_SupplierId");

        builder.HasIndex(g => g.WarehouseId)
            .HasDatabaseName("IX_GoodsReceipts_WarehouseId");

        builder.HasIndex(g => g.PoId)
            .HasDatabaseName("IX_GoodsReceipts_PoId");
    }
}

public class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("GoodsReceiptLines");

        builder.Property(l => l.Qty).HasPrecision(18, 4);
        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.UnitCostBase).HasPrecision(18, 4);
        builder.Property(l => l.LandedUnitCost).HasPrecision(18, 4);
        builder.Property(l => l.TaxPercent).HasPrecision(9, 4);
        builder.Property(l => l.LineTotal).HasPrecision(18, 2);

        builder.HasOne(l => l.PoLine)
            .WithMany()
            .HasForeignKey(l => l.PoLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Item)
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Uom)
            .WithMany()
            .HasForeignKey(l => l.UomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.GrnId)
            .HasDatabaseName("IX_GoodsReceiptLines_GrnId");

        builder.HasIndex(l => l.PoLineId)
            .HasDatabaseName("IX_GoodsReceiptLines_PoLineId");

        builder.HasIndex(l => l.ItemId)
            .HasDatabaseName("IX_GoodsReceiptLines_ItemId");
    }
}
