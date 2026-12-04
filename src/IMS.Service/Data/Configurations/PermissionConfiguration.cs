using IMS.Core.Domain.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions");

        builder.Property(p => p.Name).HasMaxLength(128).IsRequired();
        builder.Property(p => p.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Module).HasMaxLength(80).IsRequired();

        builder.HasIndex(p => p.Name).HasDatabaseName("IX_Permissions_Name").IsUnique();
        builder.HasIndex(p => new { p.Module, p.SortOrder }).HasDatabaseName("IX_Permissions_Module_SortOrder");
    }
}
