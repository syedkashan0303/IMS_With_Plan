using IMS.Core.Domain.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    public void Configure(EntityTypeBuilder<ProductionOrder> builder)
    {
        builder.ToTable("ProductionOrders");

        builder.Property(p => p.ProdNo).HasMaxLength(30).IsRequired();
        builder.Property(p => p.OrderDate).HasColumnType("date");
        builder.Property(p => p.PlannedQtyBase).HasPrecision(18, 4);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.PlannedStart).HasColumnType("date");
        builder.Property(p => p.PlannedEnd).HasColumnType("date");
        builder.Property(p => p.GoodQtyBase).HasPrecision(18, 4);
        builder.Property(p => p.ScrapQtyBase).HasPrecision(18, 4);
        builder.Property(p => p.MaterialCost).HasPrecision(18, 2);
        builder.Property(p => p.LaborCost).HasPrecision(18, 2);
        builder.Property(p => p.OverheadCost).HasPrecision(18, 2);
        builder.Property(p => p.TotalCost).HasPrecision(18, 2);
        builder.Property(p => p.UnitCost).HasPrecision(18, 4);
        builder.Property(p => p.Remarks).HasMaxLength(500);

        builder.HasOne(p => p.FinishedItem)
            .WithMany()
            .HasForeignKey(p => p.FinishedItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.Bom)
            .WithMany()
            .HasForeignKey(p => p.BomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.SourceWarehouse)
            .WithMany()
            .HasForeignKey(p => p.SourceWarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.OutputWarehouse)
            .WithMany()
            .HasForeignKey(p => p.OutputWarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.SalesOrder)
            .WithMany()
            .HasForeignKey(p => p.SalesOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Materials)
            .WithOne(m => m.ProdOrder)
            .HasForeignKey(m => m.ProdOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => p.ProdNo)
            .HasDatabaseName("IX_ProductionOrders_ProdNo")
            .IsUnique();

        builder.HasIndex(p => new { p.Status, p.OrderDate })
            .HasDatabaseName("IX_ProductionOrders_Status_Date");

        builder.HasIndex(p => p.FinishedItemId)
            .HasDatabaseName("IX_ProductionOrders_FinishedItemId");

        builder.HasIndex(p => p.BomId)
            .HasDatabaseName("IX_ProductionOrders_BomId");

        builder.HasIndex(p => p.SalesOrderId)
            .HasDatabaseName("IX_ProductionOrders_SalesOrderId");
    }
}

public class ProductionOrderMaterialConfiguration : IEntityTypeConfiguration<ProductionOrderMaterial>
{
    public void Configure(EntityTypeBuilder<ProductionOrderMaterial> builder)
    {
        builder.ToTable("ProductionOrderMaterials");

        builder.Property(m => m.RequiredQtyBase).HasPrecision(18, 4);
        builder.Property(m => m.IssuedQtyBase).HasPrecision(18, 4);
        builder.Property(m => m.ReturnedQtyBase).HasPrecision(18, 4);
        builder.Property(m => m.IssuedCost).HasPrecision(18, 4);
        builder.Property(m => m.ReturnedCost).HasPrecision(18, 4);

        builder.HasOne(m => m.Item)
            .WithMany()
            .HasForeignKey(m => m.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => m.ProdOrderId)
            .HasDatabaseName("IX_ProductionOrderMaterials_ProdOrderId");

        builder.HasIndex(m => m.ItemId)
            .HasDatabaseName("IX_ProductionOrderMaterials_ItemId");
    }
}
