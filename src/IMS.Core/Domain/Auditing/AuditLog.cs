using IMS.Core.Domain.Common;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Auditing;

/// <summary>
/// Immutable trail of entity changes, written by <c>AppDbContext.SaveChangesAsync</c>.
/// </summary>
public class AuditLog : BaseEntity
{
    public int? UserId { get; set; }

    public string? UserName { get; set; }

    public AuditAction Action { get; set; }

    public string EntityName { get; set; } = string.Empty;

    public string EntityId { get; set; } = string.Empty;

    /// <summary>JSON snapshot of the previous values (null for inserts).</summary>
    public string? OldValues { get; set; }

    /// <summary>JSON snapshot of the new values (null for deletes).</summary>
    public string? NewValues { get; set; }

    public string? IpAddress { get; set; }

    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}
