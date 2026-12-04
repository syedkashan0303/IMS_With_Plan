using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Auditing;

/// <summary>
/// One row per sign-in attempt (successful or not).
/// </summary>
public class LoginHistory : BaseEntity
{
    public int? UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public bool Succeeded { get; set; }

    public string? FailureReason { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }
}
