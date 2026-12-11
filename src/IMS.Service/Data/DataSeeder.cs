using System.Security.Claims;
using IMS.Core.Constants;
using IMS.Core.Domain.Configuration;
using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Purchase;
using IMS.Core.Domain.Security;
using IMS.Core.Domain.Users;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IMS.Service.Data;

/// <summary>
/// Idempotent seed of permissions, roles, settings and the initial administrator.
/// Safe to run on every application start.
/// </summary>
public class DataSeeder
{
    private static readonly IReadOnlyDictionary<string, (string Value, string Description)> DefaultSettings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            [SettingNames.AllowNegativeStock] = ("false", "Allow stock to go below zero."),
            [SettingNames.OverReceiptTolerancePercent] = ("5", "Allowed over-receipt percentage on GRN against PO."),
            [SettingNames.PurchaseRequireSeparateApprover] = ("false", "Require a different user than the creator to approve a purchase order."),
            [SettingNames.PurchaseDefaultTaxPercent] = ("0", "Default tax percentage on purchase order lines."),
            [SettingNames.DefaultTaxPercent] = ("0", "Default tax percentage on sales documents."),
            [SettingNames.AdjustmentApprovalThreshold] = ("0", "Stock adjustment value that requires manager approval (0 = never)."),
            [SettingNames.CompanyName] = ("Button Company", "Company name used on printed documents."),
            [SettingNames.CompanyAddress] = (string.Empty, "Company address used on printed documents."),
            [SettingNames.CompanyPhone] = (string.Empty, "Company phone used on printed documents."),
            [SettingNames.LowStockEmail] = (string.Empty, "Email address that receives low stock notifications.")
        };

    private static readonly string[] DefaultUnitsOfMeasure =
    {
        "Pcs", "Dozen", "Gross", "Kg", "Gram", "Carton", "Box", "Roll", "Meter"
    };

    private static readonly string[] DefaultExpenseTypes =
    {
        "Freight / Delivery",
        "Customs Duty",
        "Clearing Agent",
        "Loading / Unloading",
        "Port / Terminal Charges",
        "Insurance",
        "Other"
    };

    private readonly AppDbContext _dbContext;
    private readonly UserManager<User> _userManager;
    private readonly RoleManager<Role> _roleManager;
    private readonly IPermissionService _permissionService;
    private readonly SeedAdminOptions _adminOptions;
    private readonly ILogger<DataSeeder> _logger;

    public DataSeeder(
        AppDbContext dbContext,
        UserManager<User> userManager,
        RoleManager<Role> roleManager,
        IPermissionService permissionService,
        IOptions<SeedAdminOptions> adminOptions,
        ILogger<DataSeeder> logger)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _permissionService = permissionService;
        _adminOptions = adminOptions.Value;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedPermissionsAsync(cancellationToken);
        await SeedRolesAsync();
        await SeedUnitsOfMeasureAsync(cancellationToken);
        await SeedExpenseTypesAsync(cancellationToken);
        await SeedSettingsAsync(cancellationToken);
        await SeedAdminUserAsync();
        _permissionService.InvalidateCache();
    }

    private async Task SeedPermissionsAsync(CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Permissions.IgnoreQueryFilters().ToListAsync(cancellationToken);
        var changed = false;

        foreach (var definition in PermissionNames.All)
        {
            var permission = existing.FirstOrDefault(p => string.Equals(p.Name, definition.Name, StringComparison.Ordinal));

            if (permission is null)
            {
                _dbContext.Permissions.Add(new Permission
                {
                    Name = definition.Name,
                    DisplayName = definition.DisplayName,
                    Module = definition.Module,
                    SortOrder = definition.SortOrder
                });
                changed = true;
                continue;
            }

            if (permission.IsDeleted)
            {
                permission.IsDeleted = false;
                changed = true;
            }

            if (permission.DisplayName != definition.DisplayName)
            {
                permission.DisplayName = definition.DisplayName;
                changed = true;
            }

            if (permission.Module != definition.Module)
            {
                permission.Module = definition.Module;
                changed = true;
            }

            if (permission.SortOrder != definition.SortOrder)
            {
                permission.SortOrder = definition.SortOrder;
                changed = true;
            }
        }

        if (changed)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SeedRolesAsync()
    {
        foreach (var definition in DefaultRoles.All)
        {
            var role = await _roleManager.FindByNameAsync(definition.Name);

            if (role is null)
            {
                var normalizedName = definition.Name.ToUpperInvariant();
                var softDeleted = await _dbContext.Roles
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(r => r.NormalizedName == normalizedName);

                if (softDeleted is not null)
                {
                    softDeleted.IsDeleted = false;
                    softDeleted.IsSystemRole = true;
                    softDeleted.Description = definition.Description;
                    await _dbContext.SaveChangesAsync();
                    role = softDeleted;
                }
                else
                {
                    role = new Role
                    {
                        Name = definition.Name,
                        Description = definition.Description,
                        IsSystemRole = true
                    };

                    var createResult = await _roleManager.CreateAsync(role);
                    if (!createResult.Succeeded)
                    {
                        throw new BusinessException($"Could not create role '{definition.Name}': {string.Join(" ", createResult.Errors.Select(e => e.Description))}");
                    }
                }
            }
            else if (!role.IsSystemRole || role.Description != definition.Description)
            {
                role.IsSystemRole = true;
                role.Description = definition.Description;
                await _roleManager.UpdateAsync(role);
            }

            await SyncRolePermissionsAsync(role, definition.Permissions);
        }
    }

    private async Task SyncRolePermissionsAsync(Role role, IReadOnlyList<string> wantedPermissions)
    {
        var existingClaims = (await _roleManager.GetClaimsAsync(role))
            .Where(c => c.Type == ImsClaimTypes.Permission)
            .ToList();

        var wanted = new HashSet<string>(wantedPermissions, StringComparer.OrdinalIgnoreCase);
        var existing = new HashSet<string>(existingClaims.Select(c => c.Value), StringComparer.OrdinalIgnoreCase);

        foreach (var claim in existingClaims.Where(c => !wanted.Contains(c.Value)))
        {
            await _roleManager.RemoveClaimAsync(role, claim);
        }

        foreach (var permission in wantedPermissions.Where(p => !existing.Contains(p)))
        {
            await _roleManager.AddClaimAsync(role, new Claim(ImsClaimTypes.Permission, permission));
        }
    }

    private async Task SeedUnitsOfMeasureAsync(CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Set<UnitOfMeasure>()
            .IgnoreQueryFilters()
            .Select(u => u.Name)
            .ToListAsync(cancellationToken);

        var missing = DefaultUnitsOfMeasure
            .Where(name => !existing.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Select(name => new UnitOfMeasure { Name = name })
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        _dbContext.Set<UnitOfMeasure>().AddRange(missing);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedExpenseTypesAsync(CancellationToken cancellationToken)
    {
        var existing = await _dbContext.ExpenseTypes.IgnoreQueryFilters().Select(e => e.Name).ToListAsync(cancellationToken);

        var missing = DefaultExpenseTypes
            .Where(name => !existing.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Select(name => new ExpenseType { Name = name, IsActive = true })
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        _dbContext.ExpenseTypes.AddRange(missing);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedSettingsAsync(CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Settings.IgnoreQueryFilters().Select(s => s.Name).ToListAsync(cancellationToken);
        var missing = DefaultSettings
            .Where(pair => !existing.Contains(pair.Key, StringComparer.Ordinal))
            .Select(pair => new Setting
            {
                Name = pair.Key,
                Value = pair.Value.Value,
                Description = pair.Value.Description
            })
            .ToList();

        if (missing.Count > 0)
        {
            _dbContext.Settings.AddRange(missing);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SeedAdminUserAsync()
    {
        var email = _adminOptions.Email?.Trim();

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(_adminOptions.Password))
        {
            _logger.LogWarning(
                "SeedAdmin:Email / SeedAdmin:Password are not configured. The default administrator was not created.");
            return;
        }

        var userName = string.IsNullOrWhiteSpace(_adminOptions.UserName) ? email : _adminOptions.UserName.Trim();
        var user = await _userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = new User
            {
                UserName = userName,
                Email = email,
                FirstName = string.IsNullOrWhiteSpace(_adminOptions.FirstName) ? "System" : _adminOptions.FirstName,
                LastName = string.IsNullOrWhiteSpace(_adminOptions.LastName) ? "Administrator" : _adminOptions.LastName,
                EmailConfirmed = true,
                IsActive = true,
                MustChangePassword = true
            };

            var createResult = await _userManager.CreateAsync(user, _adminOptions.Password);
            if (!createResult.Succeeded)
            {
                throw new BusinessException(
                    $"Could not create the seed administrator: {string.Join(" ", createResult.Errors.Select(e => e.Description))}");
            }

            _logger.LogInformation("Seed administrator '{Email}' created.", email);
        }
        else if (!user.IsActive)
        {
            user.IsActive = true;
            await _userManager.UpdateAsync(user);
        }

        if (!await _userManager.IsInRoleAsync(user, DefaultRoles.Admin))
        {
            await _userManager.AddToRoleAsync(user, DefaultRoles.Admin);
        }
    }
}
