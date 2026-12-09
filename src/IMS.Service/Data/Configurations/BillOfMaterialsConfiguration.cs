using IMS.Core.Domain.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class BillOfMaterialsConfiguration : IEntityTypeConfiguration<BillOfMaterials>
{
    public void Configure(EntityTypeBuilder<BillOfMaterials> builder)
    {
        builder.ToTable("BillOfMaterials");

        builder.Property(b => b.BomCode).HasMaxLength(30).IsRequired();
        builder.Property(b => b.OutputQtyBase).HasPrecision(18, 4);
        builder.Property(b => b.EffectiveFrom).HasColumnType("date");
        builder.Property(b => b.Notes).HasMaxLength(500);

        builder.HasOne(b => b.FinishedItem)
            .WithMany()
            .HasForeignKey(b => b.FinishedItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(b => b.Lines)
            .WithOne(l => l.Bom)
            .HasForeignKey(l => l.BomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(b => b.BomCode)
            .HasDatabaseName("IX_BillOfMaterials_BomCode")
            .IsUnique();

        builder.HasIndex(b => new { b.FinishedItemId, b.Version })
            .HasDatabaseName("IX_BillOfMaterials_Item_Version")
            .IsUnique();

        builder.HasIndex(b => new { b.FinishedItemId, b.IsActive })
            .HasDatabaseName("IX_BillOfMaterials_Item_Active");
    }
}

public class BomLineConfiguration : IEntityTypeConfiguration<BomLine>
{
    public void Configure(EntityTypeBuilder<BomLine> builder)
    {
        builder.ToTable("BomLines");

        builder.Property(l => l.QtyBase).HasPrecision(18, 4);
        builder.Property(l => l.ScrapPercent).HasPrecision(9, 4);
        builder.Property(l => l.Remarks).HasMaxLength(300);

        builder.HasOne(l => l.ComponentItem)
            .WithMany()
            .HasForeignKey(l => l.ComponentItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.BomId)
            .HasDatabaseName("IX_BomLines_BomId");

        builder.HasIndex(l => l.ComponentItemId)
            .HasDatabaseName("IX_BomLines_ComponentItemId");
    }
}
