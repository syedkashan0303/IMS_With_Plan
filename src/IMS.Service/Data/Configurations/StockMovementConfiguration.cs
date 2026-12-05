using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("StockMovements");

        builder.HasKey(m => m.Id);

        // A business date, not a timestamp: opening stock is posted with today's date only.
        builder.Property(m => m.MovementDate).HasColumnType("date");
        builder.Property(m => m.MovementType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(m => m.QtyBase).HasPrecision(18, 4);
        builder.Property(m => m.UnitCost).HasPrecision(18, 4);
        builder.Property(m => m.ReferenceType).HasMaxLength(50).IsRequired();
        builder.Property(m => m.ReferenceNo).HasMaxLength(50).IsRequired();
        builder.Property(m => m.Remarks).HasMaxLength(500);

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(m => m.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(m => m.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        // Plan §5.8: item/warehouse/date for the ledger and reference lookups for document screens.
        builder.HasIndex(m => new { m.ItemId, m.WarehouseId, m.MovementDate })
            .HasDatabaseName("IX_StockMovements_Item_Warehouse_Date");

        builder.HasIndex(m => new { m.ReferenceType, m.ReferenceId })
            .HasDatabaseName("IX_StockMovements_Reference");
    }
}
