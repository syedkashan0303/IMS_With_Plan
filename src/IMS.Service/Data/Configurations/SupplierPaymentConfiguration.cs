using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Purchase;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> builder)
    {
        builder.ToTable("SupplierPayments");

        builder.Property(p => p.PayNo).HasMaxLength(30).IsRequired();
        builder.Property(p => p.Date).HasColumnType("date");
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.RefNo).HasMaxLength(50);
        builder.Property(p => p.Remarks).HasMaxLength(500);

        builder.HasOne(p => p.Supplier)
            .WithMany()
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Allocations)
            .WithOne(a => a.Payment)
            .HasForeignKey(a => a.PaymentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => p.PayNo)
            .HasDatabaseName("IX_SupplierPayments_PayNo")
            .IsUnique();

        builder.HasIndex(p => p.SupplierId)
            .HasDatabaseName("IX_SupplierPayments_SupplierId");

        builder.HasIndex(p => p.Date)
            .HasDatabaseName("IX_SupplierPayments_Date");
    }
}

public class SupplierPaymentAllocationConfiguration : IEntityTypeConfiguration<SupplierPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<SupplierPaymentAllocation> builder)
    {
        builder.ToTable("SupplierPaymentAllocations");

        builder.Property(a => a.Amount).HasPrecision(18, 2);

        builder.HasOne(a => a.Grn)
            .WithMany()
            .HasForeignKey(a => a.GrnId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.PaymentId)
            .HasDatabaseName("IX_SupplierPaymentAllocations_PaymentId");

        builder.HasIndex(a => a.GrnId)
            .HasDatabaseName("IX_SupplierPaymentAllocations_GrnId");
    }
}
