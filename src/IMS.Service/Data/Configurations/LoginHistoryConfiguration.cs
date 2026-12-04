using IMS.Core.Domain.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Service.Data.Configurations;

public class LoginHistoryConfiguration : IEntityTypeConfiguration<LoginHistory>
{
    public void Configure(EntityTypeBuilder<LoginHistory> builder)
    {
        builder.ToTable("LoginHistories");

        builder.Property(l => l.UserName).HasMaxLength(256).IsRequired();
        builder.Property(l => l.FailureReason).HasMaxLength(256);
        builder.Property(l => l.IpAddress).HasMaxLength(64);
        builder.Property(l => l.UserAgent).HasMaxLength(512);

        builder.HasIndex(l => l.CreatedAtUtc).HasDatabaseName("IX_LoginHistories_CreatedAtUtc");
        builder.HasIndex(l => new { l.UserId, l.CreatedAtUtc }).HasDatabaseName("IX_LoginHistories_User");
    }
}
