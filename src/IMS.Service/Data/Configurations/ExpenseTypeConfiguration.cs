using IMS.Core.Domain.Purchase;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class ExpenseTypeConfiguration : IEntityTypeConfiguration<ExpenseType>
{
    public void Configure(EntityTypeBuilder<ExpenseType> builder)
    {
        builder.ToTable("ExpenseTypes");

        builder.Property(e => e.Name).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(300);

        builder.HasIndex(e => e.Name)
            .HasDatabaseName("IX_ExpenseTypes_Name")
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => e.IsActive).HasDatabaseName("IX_ExpenseTypes_IsActive");
    }
}

public class GoodsReceiptExpenseConfiguration : IEntityTypeConfiguration<GoodsReceiptExpense>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptExpense> builder)
    {
        builder.ToTable("GoodsReceiptExpenses");

        builder.Property(e => e.PartyName).HasMaxLength(150);
        builder.Property(e => e.BillNo).HasMaxLength(50);
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.Property(e => e.AddToSupplierPayment).HasDefaultValue(false);
        builder.Property(e => e.Remarks).HasMaxLength(300);

        builder.HasOne(e => e.ExpenseType)
            .WithMany()
            .HasForeignKey(e => e.ExpenseTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.GrnId).HasDatabaseName("IX_GoodsReceiptExpenses_GrnId");
        builder.HasIndex(e => e.ExpenseTypeId).HasDatabaseName("IX_GoodsReceiptExpenses_ExpenseTypeId");
    }
}
