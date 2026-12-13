using IMS.Core.Domain.Sales;
using IMS.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");

        builder.Property(i => i.InvoiceNo).HasMaxLength(30).IsRequired();
        builder.Property(i => i.Date).HasColumnType("date");
        builder.Property(i => i.DueDate).HasColumnType("date");
        builder.Property(i => i.SubTotal).HasPrecision(18, 2);
        builder.Property(i => i.TaxTotal).HasPrecision(18, 2);
        builder.Property(i => i.Total).HasPrecision(18, 2);
        builder.Property(i => i.TotalFc).HasPrecision(18, 2);
        builder.Property(i => i.OrderScope).HasConversion<string>().HasMaxLength(20).HasDefaultValue(TradeScope.National).IsRequired();
        builder.Property(i => i.Country).HasMaxLength(80).HasDefaultValue("Pakistan").IsRequired();
        builder.Property(i => i.CurrencyCode).HasMaxLength(10).HasDefaultValue("PKR").IsRequired();
        builder.Property(i => i.PaidAmount).HasPrecision(18, 2);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(i => i.Remarks).HasMaxLength(500);

        builder.HasOne(i => i.Delivery)
            .WithMany()
            .HasForeignKey(i => i.DeliveryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.So)
            .WithMany()
            .HasForeignKey(i => i.SoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.Customer)
            .WithMany()
            .HasForeignKey(i => i.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(i => i.Lines)
            .WithOne(l => l.Invoice)
            .HasForeignKey(l => l.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(i => i.InvoiceNo)
            .HasDatabaseName("IX_Invoices_InvoiceNo")
            .IsUnique();

        builder.HasIndex(i => new { i.Status, i.Date })
            .HasDatabaseName("IX_Invoices_Status_Date");

        builder.HasIndex(i => i.CustomerId)
            .HasDatabaseName("IX_Invoices_CustomerId");

        builder.HasIndex(i => i.DeliveryId)
            .HasDatabaseName("IX_Invoices_DeliveryId");
    }
}

public class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ToTable("InvoiceLines");

        builder.Property(l => l.Qty).HasPrecision(18, 4);
        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.UnitPriceFc).HasPrecision(18, 4);
        builder.Property(l => l.TaxPercent).HasPrecision(9, 4);
        builder.Property(l => l.LineTotal).HasPrecision(18, 2);
        builder.Property(l => l.LineTotalFc).HasPrecision(18, 2);
        builder.Property(l => l.CostAtSale).HasPrecision(18, 6);
        builder.Property(l => l.LineCost).HasPrecision(18, 2);

        builder.HasOne(l => l.DeliveryLine)
            .WithMany()
            .HasForeignKey(l => l.DeliveryLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Item)
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Uom)
            .WithMany()
            .HasForeignKey(l => l.UomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.InvoiceId)
            .HasDatabaseName("IX_InvoiceLines_InvoiceId");

        builder.HasIndex(l => l.ItemId)
            .HasDatabaseName("IX_InvoiceLines_ItemId");
    }
}
