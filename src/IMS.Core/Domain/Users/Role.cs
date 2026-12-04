using IMS.Core.Domain.Common;
using Microsoft.AspNetCore.Identity;

namespace IMS.Core.Domain.Users;

/// <summary>
/// Application role. Permissions are attached to roles as role claims (Identity role claims table).
/// </summary>
public class Role : IdentityRole<int>, IAuditable, ISoftDelete
{
    public string? Description { get; set; }

    /// <summary>System roles (seeded) cannot be deleted.</summary>
    public bool IsSystemRole { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public int? CreatedByUserId { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UpdatedByUserId { get; set; }
}
