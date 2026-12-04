namespace IMS.Core.Interfaces;

/// <summary>
/// Information about the user executing the current request (audit columns, login history, ...).
/// Implemented in the web layer, consumed by the service layer.
/// </summary>
public interface IWorkContext
{
    int? UserId { get; }

    string? UserName { get; }

    string? IpAddress { get; }

    string? UserAgent { get; }

    bool IsAuthenticated { get; }
}
