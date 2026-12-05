using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable("StockBalances");

        builder.Property(b => b.QtyOnHand).HasPrecision(18, 4);
        builder.Property(b => b.AvgCost).HasPrecision(18, 4);

        // Every posting increments the version; EF puts the original value in the WHERE clause so a
        // parallel posting of the same item/warehouse fails instead of silently overwriting stock.
        builder.Property(b => b.Version).IsConcurrencyToken();

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(b => b.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(b => b.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(b => new { b.ItemId, b.WarehouseId })
            .HasDatabaseName("IX_StockBalances_Item_Warehouse")
            .IsUnique();
    }
}
