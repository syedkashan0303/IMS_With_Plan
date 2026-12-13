using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Sales;
using IMS.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable("SalesOrders");

        builder.Property(s => s.SoNo).HasMaxLength(30).IsRequired();
        builder.Property(s => s.OrderDate).HasColumnType("date");
        builder.Property(s => s.DeliveryDate).HasColumnType("date");
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(s => s.OrderScope).HasConversion<string>().HasMaxLength(20).HasDefaultValue(TradeScope.National).IsRequired();
        builder.Property(s => s.Country).HasMaxLength(80).HasDefaultValue("Pakistan").IsRequired();
        builder.Property(s => s.CurrencyCode).HasMaxLength(10).HasDefaultValue("PKR").IsRequired();
        builder.Property(s => s.SubTotal).HasPrecision(18, 2);
        builder.Property(s => s.TaxTotal).HasPrecision(18, 2);
        builder.Property(s => s.Total).HasPrecision(18, 2);
        builder.Property(s => s.SubTotalFc).HasPrecision(18, 2);
        builder.Property(s => s.TaxTotalFc).HasPrecision(18, 2);
        builder.Property(s => s.TotalFc).HasPrecision(18, 2);
        builder.Property(s => s.Remarks).HasMaxLength(500);

        builder.HasOne(s => s.Customer)
            .WithMany()
            .HasForeignKey(s => s.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Lines)
            .WithOne(l => l.So)
            .HasForeignKey(l => l.SoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => s.SoNo)
            .HasDatabaseName("IX_SalesOrders_SoNo")
            .IsUnique();

        builder.HasIndex(s => new { s.Status, s.OrderDate })
            .HasDatabaseName("IX_SalesOrders_Status_Date");

        builder.HasIndex(s => s.CustomerId)
            .HasDatabaseName("IX_SalesOrders_CustomerId");
    }
}

public class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.ToTable("SalesOrderLines");

        builder.Property(l => l.Qty).HasPrecision(18, 4);
        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.UnitPriceFc).HasPrecision(18, 4);
        builder.Property(l => l.DiscountPercent).HasPrecision(9, 4);
        builder.Property(l => l.TaxPercent).HasPrecision(9, 4);
        builder.Property(l => l.LineTotal).HasPrecision(18, 2);
        builder.Property(l => l.LineTotalFc).HasPrecision(18, 2);
        builder.Property(l => l.DeliveredQtyBase).HasPrecision(18, 4);

        builder.HasOne(l => l.Item)
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Uom)
            .WithMany()
            .HasForeignKey(l => l.UomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.SoId)
            .HasDatabaseName("IX_SalesOrderLines_SoId");

        builder.HasIndex(l => l.ItemId)
            .HasDatabaseName("IX_SalesOrderLines_ItemId");
    }
}
