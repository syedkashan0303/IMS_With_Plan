using System.Security.Claims;
using IMS.Core.Constants;
using IMS.Core.Domain.Auditing;
using IMS.Core.Domain.Users;
using IMS.Core.Interfaces;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Security;

public enum LoginStatus
{
    Success = 1,
    InvalidCredentials = 2,
    LockedOut = 3,
    Inactive = 4
}

public sealed record LoginResult(
    LoginStatus Status,
    string? Message = null,
    int? UserId = null,
    bool MustChangePassword = false)
{
    public bool Succeeded => Status == LoginStatus.Success;
}

public sealed record LoginHistoryListItem(
    long Id,
    int? UserId,
    string UserName,
    bool Succeeded,
    string? FailureReason,
    string? IpAddress,
    string? UserAgent,
    DateTime CreatedAtUtc);

public sealed class LoginHistoryQuery
{
    public string? Search { get; set; }

    public bool? Succeeded { get; set; }

    public DateTime? FromUtc { get; set; }

    public DateTime? ToUtc { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;
}

public interface IAuthService
{
    Task<LoginResult> LoginAsync(string userNameOrEmail, string password, bool rememberMe, CancellationToken cancellationToken = default);

    Task LogoutAsync();

    /// <summary>Re-issues the authentication cookie (for example after a forced password change).</summary>
    Task RefreshSignInAsync(int userId);

    Task<IPagedList<LoginHistoryListItem>> SearchLoginHistoryAsync(LoginHistoryQuery query);
}

public class AuthService : IAuthService
{
    private readonly UserManager<User> _userManager;
    private readonly SignInManager<User> _signInManager;
    private readonly AppDbContext _dbContext;
    private readonly IWorkContext _workContext;

    public AuthService(
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        AppDbContext dbContext,
        IWorkContext workContext)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _dbContext = dbContext;
        _workContext = workContext;
    }

    public async Task<LoginResult> LoginAsync(
        string userNameOrEmail,
        string password,
        bool rememberMe,
        CancellationToken cancellationToken = default)
    {
        var identifier = (userNameOrEmail ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(password))
        {
            await RecordAttemptAsync(null, identifier, false, "Missing credentials", cancellationToken);
            return new LoginResult(LoginStatus.InvalidCredentials, "Invalid user name or password.");
        }

        var user = await _userManager.FindByNameAsync(identifier)
                   ?? await _userManager.FindByEmailAsync(identifier);

        if (user is null)
        {
            await RecordAttemptAsync(null, identifier, false, "Unknown user", cancellationToken);
            return new LoginResult(LoginStatus.InvalidCredentials, "Invalid user name or password.");
        }

        if (!user.IsActive)
        {
            await RecordAttemptAsync(user.Id, identifier, false, "Account disabled", cancellationToken);
            return new LoginResult(LoginStatus.Inactive, "This account is disabled. Please contact an administrator.");
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            await RecordAttemptAsync(user.Id, identifier, false, "Account locked out", cancellationToken);
            return new LoginResult(LoginStatus.LockedOut, "This account is locked because of repeated failed attempts. Try again later.");
        }

        var result = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            var reason = result.IsLockedOut ? "Locked out after too many failed attempts" : "Invalid password";
            await RecordAttemptAsync(user.Id, identifier, false, reason, cancellationToken);

            return result.IsLockedOut
                ? new LoginResult(LoginStatus.LockedOut, "Too many failed attempts. This account is locked for 15 minutes.")
                : new LoginResult(LoginStatus.InvalidCredentials, "Invalid user name or password.");
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        user.LastLoginAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        await SignInWithClaimsAsync(user, rememberMe);
        await RecordAttemptAsync(user.Id, user.UserName ?? identifier, true, null, cancellationToken);

        return new LoginResult(LoginStatus.Success, null, user.Id, user.MustChangePassword);
    }

    public async Task LogoutAsync() => await _signInManager.SignOutAsync();

    public async Task RefreshSignInAsync(int userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return;
        }

        await SignInWithClaimsAsync(user, isPersistent: false);
    }

    public async Task<IPagedList<LoginHistoryListItem>> SearchLoginHistoryAsync(LoginHistoryQuery query)
    {
        var history = _dbContext.LoginHistories.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            history = history.Where(h =>
                h.UserName.Contains(search) ||
                (h.IpAddress != null && h.IpAddress.Contains(search)));
        }

        if (query.Succeeded.HasValue)
        {
            history = history.Where(h => h.Succeeded == query.Succeeded.Value);
        }

        if (query.FromUtc.HasValue)
        {
            history = history.Where(h => h.CreatedAtUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            history = history.Where(h => h.CreatedAtUtc <= query.ToUtc.Value);
        }

        var projected = history
            .OrderByDescending(h => h.CreatedAtUtc)
            .Select(h => new LoginHistoryListItem(
                h.Id,
                h.UserId,
                h.UserName,
                h.Succeeded,
                h.FailureReason,
                h.IpAddress,
                h.UserAgent,
                h.CreatedAtUtc));

        return await projected.ToPagedListAsync(query.PageIndex, query.PageSize);
    }

    private async Task SignInWithClaimsAsync(User user, bool isPersistent)
    {
        var principal = await _signInManager.CreateUserPrincipalAsync(user);

        if (principal.Identity is ClaimsIdentity identity)
        {
            identity.AddClaim(new Claim(ImsClaimTypes.FullName, user.FullName));

            if (user.MustChangePassword)
            {
                identity.AddClaim(new Claim(ImsClaimTypes.MustChangePassword, "true"));
            }
        }

        var properties = new AuthenticationProperties { IsPersistent = isPersistent };

        await _signInManager.Context.SignInAsync(IdentityConstants.ApplicationScheme, principal, properties);
    }

    private async Task RecordAttemptAsync(int? userId, string userName, bool succeeded, string? failureReason, CancellationToken cancellationToken)
    {
        _dbContext.LoginHistories.Add(new LoginHistory
        {
            UserId = userId,
            UserName = string.IsNullOrWhiteSpace(userName) ? "(empty)" : userName,
            Succeeded = succeeded,
            FailureReason = failureReason,
            IpAddress = _workContext.IpAddress,
            UserAgent = Truncate(_workContext.UserAgent, 512)
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
