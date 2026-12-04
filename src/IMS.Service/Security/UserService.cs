using IMS.Core.Domain.Users;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Security;

/// <summary>Row of the users grid.</summary>
public sealed record UserListItem(
    int Id,
    string FullName,
    string UserName,
    string Email,
    bool IsActive,
    bool IsLockedOut,
    bool MustChangePassword,
    string Roles,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc);

public sealed record UserEditData(User User, IReadOnlyList<int> RoleIds);

public sealed class UserSearchQuery
{
    public string? Search { get; set; }

    public int? RoleId { get; set; }

    public bool? IsActive { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class UserCreateRequest
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? PhoneNumber { get; set; }

    public string Password { get; set; } = string.Empty;

    public bool MustChangePassword { get; set; } = true;

    public List<int> RoleIds { get; set; } = new();
}

public sealed class UserUpdateRequest
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? PhoneNumber { get; set; }

    public bool IsActive { get; set; } = true;

    public List<int> RoleIds { get; set; } = new();
}

public interface IUserService
{
    Task<IPagedList<UserListItem>> SearchAsync(UserSearchQuery query);

    Task<User?> GetByIdAsync(int id);

    Task<UserEditData?> GetForEditAsync(int id);

    Task<int> CreateAsync(UserCreateRequest request);

    Task UpdateAsync(int id, UserUpdateRequest request);

    Task SetActiveAsync(int id, bool isActive);

    Task ResetPasswordAsync(int id, string newPassword, bool mustChangePassword);

    Task ChangePasswordAsync(int userId, string currentPassword, string newPassword);
}

public class UserService : IUserService
{
    private readonly AppDbContext _dbContext;
    private readonly UserManager<User> _userManager;

    public UserService(AppDbContext dbContext, UserManager<User> userManager)
    {
        _dbContext = dbContext;
        _userManager = userManager;
    }

    public async Task<IPagedList<UserListItem>> SearchAsync(UserSearchQuery query)
    {
        var users = _dbContext.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            users = users.Where(u =>
                u.FirstName.Contains(search) ||
                u.LastName.Contains(search) ||
                (u.UserName != null && u.UserName.Contains(search)) ||
                (u.Email != null && u.Email.Contains(search)));
        }

        if (query.IsActive.HasValue)
        {
            users = users.Where(u => u.IsActive == query.IsActive.Value);
        }

        if (query.RoleId.HasValue)
        {
            var roleId = query.RoleId.Value;
            users = users.Where(u => _dbContext.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));
        }

        users = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("username", "desc") => users.OrderByDescending(u => u.UserName),
            ("username", _) => users.OrderBy(u => u.UserName),
            ("email", "desc") => users.OrderByDescending(u => u.Email),
            ("email", _) => users.OrderBy(u => u.Email),
            ("lastlogin", "asc") => users.OrderBy(u => u.LastLoginAtUtc),
            ("lastlogin", _) => users.OrderByDescending(u => u.LastLoginAtUtc),
            ("createdat", "asc") => users.OrderBy(u => u.CreatedAtUtc),
            ("createdat", _) => users.OrderByDescending(u => u.CreatedAtUtc),
            ("fullname", "desc") => users.OrderByDescending(u => u.FirstName).ThenByDescending(u => u.LastName),
            _ => users.OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
        };

        var page = await users.ToPagedListAsync(query.PageIndex, query.PageSize);
        var pageIds = page.Select(u => u.Id).ToList();

        var roleNames = await (
                from userRole in _dbContext.UserRoles.AsNoTracking()
                join role in _dbContext.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                where pageIds.Contains(userRole.UserId)
                select new { userRole.UserId, RoleName = role.Name })
            .ToListAsync();

        var rolesByUser = roleNames
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.RoleName).OrderBy(n => n)));

        var now = DateTimeOffset.UtcNow;

        var items = page.Select(u => new UserListItem(
            u.Id,
            u.FullName,
            u.UserName ?? string.Empty,
            u.Email ?? string.Empty,
            u.IsActive,
            u.LockoutEnd.HasValue && u.LockoutEnd.Value > now,
            u.MustChangePassword,
            rolesByUser.TryGetValue(u.Id, out var names) ? names : string.Empty,
            u.LastLoginAtUtc,
            u.CreatedAtUtc)).ToList();

        return PagedList<UserListItem>.FromPage(items, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public Task<User?> GetByIdAsync(int id) => _dbContext.Users.FirstOrDefaultAsync(u => u.Id == id);

    public async Task<UserEditData?> GetForEditAsync(int id)
    {
        var user = await GetByIdAsync(id);
        if (user is null)
        {
            return null;
        }

        var roleIds = await _dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == id)
            .Select(ur => ur.RoleId)
            .ToListAsync();

        return new UserEditData(user, roleIds);
    }

    public async Task<int> CreateAsync(UserCreateRequest request)
    {
        var userName = (request.UserName ?? string.Empty).Trim();
        var email = (request.Email ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(userName))
        {
            throw new BusinessException("User name is required.");
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new BusinessException("Email is required.");
        }

        if (await _userManager.FindByNameAsync(userName) is not null)
        {
            throw new BusinessException($"The user name '{userName}' is already taken.");
        }

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            throw new BusinessException($"The email '{email}' is already registered.");
        }

        var user = new User
        {
            UserName = userName,
            Email = email,
            FirstName = request.FirstName?.Trim() ?? string.Empty,
            LastName = request.LastName?.Trim() ?? string.Empty,
            PhoneNumber = request.PhoneNumber?.Trim(),
            IsActive = true,
            MustChangePassword = request.MustChangePassword,
            EmailConfirmed = true
        };

        var result = await _userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }

        await SyncRolesAsync(user, request.RoleIds);
        return user.Id;
    }

    public async Task UpdateAsync(int id, UserUpdateRequest request)
    {
        var user = await _userManager.FindByIdAsync(id.ToString())
                   ?? throw new BusinessException("User not found.");

        var email = (request.Email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new BusinessException("Email is required.");
        }

        var existingWithEmail = await _userManager.FindByEmailAsync(email);
        if (existingWithEmail is not null && existingWithEmail.Id != id)
        {
            throw new BusinessException($"The email '{email}' is already registered.");
        }

        user.FirstName = request.FirstName?.Trim() ?? string.Empty;
        user.LastName = request.LastName?.Trim() ?? string.Empty;
        user.PhoneNumber = request.PhoneNumber?.Trim();
        user.IsActive = request.IsActive;

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            var emailResult = await _userManager.SetEmailAsync(user, email);
            if (!emailResult.Succeeded)
            {
                throw new BusinessException(JoinErrors(emailResult));
            }
        }

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }

        await SyncRolesAsync(user, request.RoleIds);
    }

    public async Task SetActiveAsync(int id, bool isActive)
    {
        var user = await _userManager.FindByIdAsync(id.ToString())
                   ?? throw new BusinessException("User not found.");

        user.IsActive = isActive;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }
    }

    public async Task ResetPasswordAsync(int id, string newPassword, bool mustChangePassword)
    {
        var user = await _userManager.FindByIdAsync(id.ToString())
                   ?? throw new BusinessException("User not found.");

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }

        user.MustChangePassword = mustChangePassword;
        user.PasswordChangedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        await _userManager.ResetAccessFailedCountAsync(user);
        await _userManager.SetLockoutEndDateAsync(user, null);
    }

    public async Task ChangePasswordAsync(int userId, string currentPassword, string newPassword)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString())
                   ?? throw new BusinessException("User not found.");

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }

        user.MustChangePassword = false;
        user.PasswordChangedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
    }

    private async Task SyncRolesAsync(User user, IReadOnlyCollection<int> roleIds)
    {
        var wanted = roleIds.Count == 0
            ? new List<string>()
            : await _dbContext.Roles
                .Where(r => roleIds.Contains(r.Id))
                .Select(r => r.Name!)
                .ToListAsync();

        var current = await _userManager.GetRolesAsync(user);

        var toRemove = current.Except(wanted, StringComparer.OrdinalIgnoreCase).ToArray();
        if (toRemove.Length > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(user, toRemove);
            if (!removeResult.Succeeded)
            {
                throw new BusinessException(JoinErrors(removeResult));
            }
        }

        var toAdd = wanted.Except(current, StringComparer.OrdinalIgnoreCase).ToArray();
        if (toAdd.Length > 0)
        {
            var addResult = await _userManager.AddToRolesAsync(user, toAdd);
            if (!addResult.Succeeded)
            {
                throw new BusinessException(JoinErrors(addResult));
            }
        }
    }

    private static string JoinErrors(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
