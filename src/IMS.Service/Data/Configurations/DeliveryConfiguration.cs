using IMS.Core.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.ToTable("Deliveries");

        builder.Property(d => d.DeliveryNo).HasMaxLength(30).IsRequired();
        builder.Property(d => d.Date).HasColumnType("date");
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(d => d.VehicleNo).HasMaxLength(50);
        builder.Property(d => d.Remarks).HasMaxLength(500);

        builder.HasOne(d => d.So)
            .WithMany()
            .HasForeignKey(d => d.SoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.Customer)
            .WithMany()
            .HasForeignKey(d => d.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.Warehouse)
            .WithMany()
            .HasForeignKey(d => d.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(d => d.Lines)
            .WithOne(l => l.Delivery)
            .HasForeignKey(l => l.DeliveryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(d => d.DeliveryNo)
            .HasDatabaseName("IX_Deliveries_DeliveryNo")
            .IsUnique();

        builder.HasIndex(d => new { d.Status, d.Date })
            .HasDatabaseName("IX_Deliveries_Status_Date");

        builder.HasIndex(d => d.SoId)
            .HasDatabaseName("IX_Deliveries_SoId");

        builder.HasIndex(d => d.CustomerId)
            .HasDatabaseName("IX_Deliveries_CustomerId");
    }
}

public class DeliveryLineConfiguration : IEntityTypeConfiguration<DeliveryLine>
{
    public void Configure(EntityTypeBuilder<DeliveryLine> builder)
    {
        builder.ToTable("DeliveryLines");

        builder.Property(l => l.Qty).HasPrecision(18, 4);
        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.UnitPriceFc).HasPrecision(18, 4);
        builder.Property(l => l.DiscountPercent).HasPrecision(9, 4);
        builder.Property(l => l.TaxPercent).HasPrecision(9, 4);
        builder.Property(l => l.LineTotal).HasPrecision(18, 2);
        builder.Property(l => l.LineTotalFc).HasPrecision(18, 2);
        builder.Property(l => l.CostAtSale).HasPrecision(18, 6);
        builder.Property(l => l.LineCost).HasPrecision(18, 2);

        builder.HasOne(l => l.SoLine)
            .WithMany()
            .HasForeignKey(l => l.SoLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Item)
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Uom)
            .WithMany()
            .HasForeignKey(l => l.UomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.DeliveryId)
            .HasDatabaseName("IX_DeliveryLines_DeliveryId");

        builder.HasIndex(l => l.ItemId)
            .HasDatabaseName("IX_DeliveryLines_ItemId");
    }
}
