using IMS.Core.Interfaces;

namespace IMS.Service.Data;

/// <summary>
/// Work context used outside an HTTP request (design time, seeding, background jobs).
/// The web layer registers the real implementation.
/// </summary>
public sealed class NullWorkContext : IWorkContext
{
    public int? UserId => null;

    public string? UserName => null;

    public string? IpAddress => null;

    public string? UserAgent => null;

    public bool IsAuthenticated => false;
}
