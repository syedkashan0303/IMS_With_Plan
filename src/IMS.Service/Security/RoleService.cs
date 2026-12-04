using IMS.Core.Constants;
using IMS.Core.Domain.Users;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Security;

/// <summary>Row of the roles grid.</summary>
public sealed record RoleListItem(
    int Id,
    string Name,
    string? Description,
    bool IsSystemRole,
    int UserCount,
    int PermissionCount,
    DateTime CreatedAtUtc);

/// <summary>Role with the permission names currently granted to it.</summary>
public sealed record RoleEditData(Role Role, IReadOnlyList<string> Permissions);

public sealed class RoleSearchQuery
{
    public string? Search { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class RoleSaveRequest
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public List<string> Permissions { get; set; } = new();
}

public interface IRoleService
{
    Task<IPagedList<RoleListItem>> SearchAsync(RoleSearchQuery query);

    Task<Role?> GetByIdAsync(int id);

    Task<RoleEditData?> GetForEditAsync(int id);

    Task<IReadOnlyList<Role>> GetAllAsync();

    Task<int> CreateAsync(RoleSaveRequest request);

    Task UpdateAsync(int id, RoleSaveRequest request);

    Task DeleteAsync(int id);
}

public class RoleService : IRoleService
{
    private readonly AppDbContext _dbContext;
    private readonly RoleManager<Role> _roleManager;
    private readonly IPermissionService _permissionService;

    public RoleService(AppDbContext dbContext, RoleManager<Role> roleManager, IPermissionService permissionService)
    {
        _dbContext = dbContext;
        _roleManager = roleManager;
        _permissionService = permissionService;
    }

    public async Task<IPagedList<RoleListItem>> SearchAsync(RoleSearchQuery query)
    {
        var roles = _dbContext.Roles.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            roles = roles.Where(r =>
                (r.Name != null && r.Name.Contains(search)) ||
                (r.Description != null && r.Description.Contains(search)));
        }

        roles = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => roles.OrderByDescending(r => r.Name),
            ("createdat", "desc") => roles.OrderByDescending(r => r.CreatedAtUtc),
            ("createdat", _) => roles.OrderBy(r => r.CreatedAtUtc),
            _ => roles.OrderBy(r => r.Name)
        };

        var projected = roles.Select(r => new RoleListItem(
            r.Id,
            r.Name ?? string.Empty,
            r.Description,
            r.IsSystemRole,
            _dbContext.UserRoles.Count(ur => ur.RoleId == r.Id),
            _dbContext.RoleClaims.Count(c => c.RoleId == r.Id && c.ClaimType == ImsClaimTypes.Permission),
            r.CreatedAtUtc));

        return await projected.ToPagedListAsync(query.PageIndex, query.PageSize);
    }

    public Task<Role?> GetByIdAsync(int id) => _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == id);

    public async Task<RoleEditData?> GetForEditAsync(int id)
    {
        var role = await GetByIdAsync(id);
        if (role is null)
        {
            return null;
        }

        var permissions = await _permissionService.GetRolePermissionsAsync(id);
        return new RoleEditData(role, permissions);
    }

    public async Task<IReadOnlyList<Role>> GetAllAsync() =>
        await _dbContext.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync();

    public async Task<int> CreateAsync(RoleSaveRequest request)
    {
        var name = (request.Name ?? string.Empty).Trim();
        ValidateName(name);

        // A soft deleted role with the same name can be restored instead of blocking the unique index.
        var deleted = await _dbContext.Roles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.NormalizedName == name.ToUpperInvariant());

        if (deleted is not null)
        {
            if (!deleted.IsDeleted)
            {
                throw new BusinessException($"A role named '{name}' already exists.");
            }

            deleted.IsDeleted = false;
            deleted.Name = name;
            deleted.Description = request.Description;
            deleted.UpdatedAtUtc = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync();
            await _permissionService.UpdateRolePermissionsAsync(deleted.Id, request.Permissions);
            return deleted.Id;
        }

        var role = new Role
        {
            Name = name,
            Description = request.Description?.Trim(),
            IsSystemRole = false
        };

        var result = await _roleManager.CreateAsync(role);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }

        await _permissionService.UpdateRolePermissionsAsync(role.Id, request.Permissions);
        return role.Id;
    }

    public async Task UpdateAsync(int id, RoleSaveRequest request)
    {
        var role = await _roleManager.FindByIdAsync(id.ToString())
                   ?? throw new BusinessException("Role not found.");

        var name = (request.Name ?? string.Empty).Trim();
        ValidateName(name);

        if (IsAdminRole(role) && !string.Equals(role.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("The Admin role cannot be renamed.");
        }

        role.Name = name;
        role.Description = request.Description?.Trim();

        var result = await _roleManager.UpdateAsync(role);
        if (!result.Succeeded)
        {
            throw new BusinessException(JoinErrors(result));
        }

        await _permissionService.UpdateRolePermissionsAsync(role.Id, request.Permissions);
    }

    public async Task DeleteAsync(int id)
    {
        var role = await _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == id)
                   ?? throw new BusinessException("Role not found.");

        if (role.IsSystemRole || IsAdminRole(role))
        {
            throw new BusinessException("System roles cannot be deleted.");
        }

        if (await _dbContext.UserRoles.AnyAsync(ur => ur.RoleId == id))
        {
            throw new BusinessException("This role is assigned to users. Remove it from those users first.");
        }

        role.IsDeleted = true;
        await _dbContext.SaveChangesAsync();
        _permissionService.InvalidateCache();
    }

    private static bool IsAdminRole(Role role) =>
        string.Equals(role.Name, DefaultRoles.Admin, StringComparison.OrdinalIgnoreCase);

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException("Role name is required.");
        }

        if (name.Length > 100)
        {
            throw new BusinessException("Role name cannot be longer than 100 characters.");
        }
    }

    private static string JoinErrors(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
