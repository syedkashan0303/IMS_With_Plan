using IMS.Core.Domain.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.ToTable("DocumentSequences");

        builder.Property(s => s.DocType).HasMaxLength(10).IsRequired();
        builder.Property(s => s.Prefix).HasMaxLength(10).IsRequired();

        // One counter per document type and year (plan §8.7).
        builder.HasIndex(s => new { s.DocType, s.Year })
            .HasDatabaseName("IX_DocumentSequences_DocType_Year")
            .IsUnique();
    }
}
