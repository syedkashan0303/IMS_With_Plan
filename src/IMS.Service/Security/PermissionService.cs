using IMS.Core.Constants;
using IMS.Core.Domain.Security;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace IMS.Service.Security;

/// <summary>Permissions grouped by module for the role permission tree.</summary>
public sealed record PermissionGroup(string Module, IReadOnlyList<Permission> Permissions);

/// <summary>
/// Reads the permission catalog and the permissions granted to roles/users.
/// Results are cached briefly so every request does not hit the database.
/// </summary>
public interface IPermissionService
{
    Task<IReadOnlyList<Permission>> GetAllAsync();

    Task<IReadOnlyList<PermissionGroup>> GetGroupsAsync();

    Task<IReadOnlyList<string>> GetRolePermissionsAsync(int roleId);

    Task<IReadOnlyList<string>> GetUserPermissionsAsync(int userId);

    Task<bool> AuthorizeAsync(int userId, string permissionName);

    Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionNames);

    /// <summary>Drops the cached permission sets (call after roles/permissions change).</summary>
    void InvalidateCache();
}

public class PermissionService : IPermissionService
{
    private const string CacheVersionKey = "ims.permissions.version";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private static readonly HashSet<string> KnownPermissions = new(PermissionNames.AllNames, StringComparer.OrdinalIgnoreCase);

    private readonly AppDbContext _dbContext;
    private readonly IMemoryCache _cache;

    public PermissionService(AppDbContext dbContext, IMemoryCache cache)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<IReadOnlyList<Permission>> GetAllAsync() =>
        await _dbContext.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Module)
            .ThenBy(p => p.SortOrder)
            .ToListAsync();

    public async Task<IReadOnlyList<PermissionGroup>> GetGroupsAsync()
    {
        var permissions = await GetAllAsync();
        var moduleOrder = PermissionNames.Modules.Select((name, index) => new { name, index })
            .ToDictionary(x => x.name, x => x.index, StringComparer.OrdinalIgnoreCase);

        return permissions
            .GroupBy(p => p.Module)
            .OrderBy(g => moduleOrder.TryGetValue(g.Key, out var index) ? index : int.MaxValue)
            .Select(g => new PermissionGroup(g.Key, g.OrderBy(p => p.SortOrder).ToArray()))
            .ToArray();
    }

    public async Task<IReadOnlyList<string>> GetRolePermissionsAsync(int roleId) =>
        await _dbContext.RoleClaims
            .AsNoTracking()
            .Where(c => c.RoleId == roleId && c.ClaimType == ImsClaimTypes.Permission)
            .Select(c => c.ClaimValue!)
            .Distinct()
            .ToListAsync();

    public async Task<IReadOnlyList<string>> GetUserPermissionsAsync(int userId)
    {
        var cacheKey = BuildUserCacheKey(userId);

        if (_cache.TryGetValue<IReadOnlyList<string>>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        var roleIds = await _dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Select(ur => ur.RoleId)
            .ToListAsync();

        var permissions = roleIds.Count == 0
            ? new List<string>()
            : await _dbContext.RoleClaims
                .AsNoTracking()
                .Where(c => roleIds.Contains(c.RoleId) && c.ClaimType == ImsClaimTypes.Permission)
                .Select(c => c.ClaimValue!)
                .Distinct()
                .ToListAsync();

        _cache.Set(cacheKey, (IReadOnlyList<string>)permissions, CacheDuration);
        return permissions;
    }

    public async Task<bool> AuthorizeAsync(int userId, string permissionName)
    {
        if (string.IsNullOrWhiteSpace(permissionName))
        {
            return false;
        }

        var permissions = await GetUserPermissionsAsync(userId);
        return permissions.Contains(permissionName, StringComparer.OrdinalIgnoreCase);
    }

    public async Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionNames)
    {
        var role = await _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == roleId)
                   ?? throw new BusinessException("Role not found.");

        var requested = new HashSet<string>(
            permissionNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var unknown = requested.Where(p => !KnownPermissions.Contains(p)).ToArray();
        if (unknown.Length > 0)
        {
            throw new BusinessException($"Unknown permission(s): {string.Join(", ", unknown)}.");
        }

        // The Admin role must always be able to manage users and roles, otherwise nobody can fix access.
        if (string.Equals(role.Name, DefaultRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            requested.Add(PermissionNames.UsersManage);
            requested.Add(PermissionNames.RolesManage);
        }

        var existing = await _dbContext.RoleClaims
            .Where(c => c.RoleId == roleId && c.ClaimType == ImsClaimTypes.Permission)
            .ToListAsync();

        var existingNames = new HashSet<string>(
            existing.Select(c => c.ClaimValue ?? string.Empty),
            StringComparer.OrdinalIgnoreCase);

        foreach (var claim in existing.Where(c => !requested.Contains(c.ClaimValue ?? string.Empty)))
        {
            _dbContext.RoleClaims.Remove(claim);
        }

        foreach (var name in requested.Where(name => !existingNames.Contains(name)))
        {
            _dbContext.RoleClaims.Add(new IdentityRoleClaim<int>
            {
                RoleId = roleId,
                ClaimType = ImsClaimTypes.Permission,
                ClaimValue = name
            });
        }

        await _dbContext.SaveChangesAsync();
        InvalidateCache();
    }

    public void InvalidateCache() => _cache.Set(CacheVersionKey, GetCacheVersion() + 1);

    private int GetCacheVersion() =>
        _cache.TryGetValue(CacheVersionKey, out int version) ? version : 0;

    private string BuildUserCacheKey(int userId) => $"ims.permissions.v{GetCacheVersion()}.user.{userId}";
}
