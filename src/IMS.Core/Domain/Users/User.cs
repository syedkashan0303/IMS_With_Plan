using IMS.Core.Domain.Common;
using Microsoft.AspNetCore.Identity;

namespace IMS.Core.Domain.Users;

/// <summary>
/// Application user. Keys are <see cref="int"/> so the rest of the domain can reference users with simple foreign keys.
/// </summary>
public class User : IdentityUser<int>, IAuditable, ISoftDelete
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    /// <summary>Display name, not persisted (ignored in the EF configuration).</summary>
    public string FullName => string.IsNullOrWhiteSpace(LastName) ? FirstName : $"{FirstName} {LastName}".Trim();

    public bool IsActive { get; set; } = true;

    /// <summary>When true the user must change the password before using the application.</summary>
    public bool MustChangePassword { get; set; }

    public DateTime? PasswordChangedAtUtc { get; set; }

    public DateTime? LastLoginAtUtc { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public int? CreatedByUserId { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UpdatedByUserId { get; set; }
}
