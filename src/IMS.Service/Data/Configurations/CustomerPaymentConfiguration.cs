using IMS.Core.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class CustomerPaymentConfiguration : IEntityTypeConfiguration<CustomerPayment>
{
    public void Configure(EntityTypeBuilder<CustomerPayment> builder)
    {
        builder.ToTable("CustomerPayments");

        builder.Property(p => p.PayNo).HasMaxLength(30).IsRequired();
        builder.Property(p => p.Date).HasColumnType("date");
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.RefNo).HasMaxLength(50);
        builder.Property(p => p.NextPaymentDate).HasColumnType("date");
        builder.Property(p => p.Remarks).HasMaxLength(500);

        builder.HasOne(p => p.Customer)
            .WithMany()
            .HasForeignKey(p => p.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Allocations)
            .WithOne(a => a.Payment)
            .HasForeignKey(a => a.PaymentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => p.PayNo)
            .HasDatabaseName("IX_CustomerPayments_PayNo")
            .IsUnique();

        builder.HasIndex(p => p.CustomerId)
            .HasDatabaseName("IX_CustomerPayments_CustomerId");

        builder.HasIndex(p => new { p.Date })
            .HasDatabaseName("IX_CustomerPayments_Date");
    }
}

public class CustomerPaymentAllocationConfiguration : IEntityTypeConfiguration<CustomerPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<CustomerPaymentAllocation> builder)
    {
        builder.ToTable("CustomerPaymentAllocations");

        builder.Property(a => a.Amount).HasPrecision(18, 2);

        builder.HasOne(a => a.Invoice)
            .WithMany()
            .HasForeignKey(a => a.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.PaymentId)
            .HasDatabaseName("IX_CustomerPaymentAllocations_PaymentId");

        builder.HasIndex(a => a.InvoiceId)
            .HasDatabaseName("IX_CustomerPaymentAllocations_InvoiceId");
    }
}
