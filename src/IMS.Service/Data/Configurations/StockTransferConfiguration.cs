using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("StockTransfers");

        builder.Property(t => t.TransferNo).HasMaxLength(30).IsRequired();
        builder.Property(t => t.Date).HasColumnType("date");
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(t => t.TotalQty).HasPrecision(18, 4);
        builder.Property(t => t.Remarks).HasMaxLength(500);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(t => t.FromWarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(t => t.ToWarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => t.TransferNo)
            .HasDatabaseName("IX_StockTransfers_TransferNo")
            .IsUnique();

        builder.HasIndex(t => new { t.Status, t.Date })
            .HasDatabaseName("IX_StockTransfers_Status_Date");

        builder.HasIndex(t => t.FromWarehouseId)
            .HasDatabaseName("IX_StockTransfers_FromWarehouseId");

        builder.HasIndex(t => t.ToWarehouseId)
            .HasDatabaseName("IX_StockTransfers_ToWarehouseId");
    }
}

public class StockTransferLineConfiguration : IEntityTypeConfiguration<StockTransferLine>
{
    public void Configure(EntityTypeBuilder<StockTransferLine> builder)
    {
        builder.ToTable("StockTransferLines");

        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.UnitCost).HasPrecision(18, 4);

        builder.HasOne<StockTransfer>()
            .WithMany(t => t.Lines)
            .HasForeignKey(l => l.TransferId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(l => l.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.TransferId)
            .HasDatabaseName("IX_StockTransferLines_TransferId");

        builder.HasIndex(l => l.ItemId)
            .HasDatabaseName("IX_StockTransferLines_ItemId");
    }
}
