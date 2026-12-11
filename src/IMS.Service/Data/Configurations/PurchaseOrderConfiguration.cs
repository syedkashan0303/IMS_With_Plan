using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Purchase;
using IMS.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("PurchaseOrders");

        builder.Property(p => p.PoNo).HasMaxLength(30).IsRequired();
        builder.Property(p => p.OrderDate).HasColumnType("date");
        builder.Property(p => p.ExpectedDate).HasColumnType("date");
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.OrderScope).HasConversion<string>().HasMaxLength(20).HasDefaultValue(TradeScope.National).IsRequired();
        builder.Property(p => p.Country).HasMaxLength(80).HasDefaultValue("Pakistan").IsRequired();
        builder.Property(p => p.CurrencyCode).HasMaxLength(10).HasDefaultValue("PKR").IsRequired();
        builder.Property(p => p.SubTotal).HasPrecision(18, 2);
        builder.Property(p => p.TaxTotal).HasPrecision(18, 2);
        builder.Property(p => p.Total).HasPrecision(18, 2);
        builder.Property(p => p.SubTotalFc).HasPrecision(18, 2);
        builder.Property(p => p.TaxTotalFc).HasPrecision(18, 2);
        builder.Property(p => p.TotalFc).HasPrecision(18, 2);
        builder.Property(p => p.Remarks).HasMaxLength(500);

        builder.HasOne(p => p.Supplier)
            .WithMany()
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Lines)
            .WithOne(l => l.Po)
            .HasForeignKey(l => l.PoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => p.PoNo)
            .HasDatabaseName("IX_PurchaseOrders_PoNo")
            .IsUnique();

        builder.HasIndex(p => new { p.Status, p.OrderDate })
            .HasDatabaseName("IX_PurchaseOrders_Status_Date");

        builder.HasIndex(p => p.SupplierId)
            .HasDatabaseName("IX_PurchaseOrders_SupplierId");
    }
}

public class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("PurchaseOrderLines");

        builder.Property(l => l.Qty).HasPrecision(18, 4);
        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.UnitPriceFc).HasPrecision(18, 4);
        builder.Property(l => l.TaxPercent).HasPrecision(9, 4);
        builder.Property(l => l.LineTotal).HasPrecision(18, 2);
        builder.Property(l => l.LineTotalFc).HasPrecision(18, 2);
        builder.Property(l => l.ReceivedQtyBase).HasPrecision(18, 4);

        builder.HasOne(l => l.Item)
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Uom)
            .WithMany()
            .HasForeignKey(l => l.UomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.PoId)
            .HasDatabaseName("IX_PurchaseOrderLines_PoId");

        builder.HasIndex(l => l.ItemId)
            .HasDatabaseName("IX_PurchaseOrderLines_ItemId");
    }
}
