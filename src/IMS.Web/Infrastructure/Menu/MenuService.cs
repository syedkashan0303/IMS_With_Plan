using IMS.Core.Constants;
using IMS.Core.Interfaces;
using IMS.Service.Security;

namespace IMS.Web.Infrastructure.Menu;

public interface IMenuService
{
    Task<IReadOnlyList<MenuItem>> GetMenuAsync(string currentPath);
}

/// <summary>
/// Builds the sidebar tree and removes everything the current user may not open.
/// </summary>
public class MenuService : IMenuService
{
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public MenuService(IPermissionService permissionService, IWorkContext workContext)
    {
        _permissionService = permissionService;
        _workContext = workContext;
    }

    public async Task<IReadOnlyList<MenuItem>> GetMenuAsync(string currentPath)
    {
        if (_workContext.UserId is not { } userId)
        {
            return Array.Empty<MenuItem>();
        }

        var permissions = await _permissionService.GetUserPermissionsAsync(userId);
        var allowed = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);

        var visible = new List<MenuItem>();

        foreach (var item in BuildDefinition())
        {
            if (item.Children.Count > 0)
            {
                var children = item.Children.Where(child => IsAllowed(child, allowed)).ToList();
                if (children.Count == 0)
                {
                    continue;
                }

                item.Children.Clear();
                item.Children.AddRange(children);
                visible.Add(item);
            }
            else if (IsAllowed(item, allowed))
            {
                visible.Add(item);
            }
        }

        MarkActive(visible, currentPath);
        return visible;
    }

    private static bool IsAllowed(MenuItem item, HashSet<string> permissions) =>
        string.IsNullOrEmpty(item.Permission) || permissions.Contains(item.Permission);

    private static void MarkActive(IEnumerable<MenuItem> items, string path)
    {
        foreach (var item in items)
        {
            foreach (var child in item.Children)
            {
                child.IsActive = IsPathActive(child.Url, path);
            }

            item.IsActive = item.Children.Count == 0 && IsPathActive(item.Url, path);
        }
    }

    private static bool IsPathActive(string? url, string path)
    {
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        if (string.Equals(path, "/", StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(url, "/Dashboard", StringComparison.OrdinalIgnoreCase);
        }

        return path.Equals(url, StringComparison.OrdinalIgnoreCase)
               || path.StartsWith(url + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The single source of truth for the sidebar structure.</summary>
    private static List<MenuItem> BuildDefinition() => new()
    {
        new MenuItem
        {
            Title = "Dashboard",
            Icon = "bi-speedometer2",
            Url = "/Dashboard",
            Permission = PermissionNames.DashboardView
        },
        new MenuItem
        {
            Title = "Masters",
            Icon = "bi-box-seam",
            Children = new List<MenuItem>
            {
                new() { Title = "Items", Icon = "bi-circle", Url = "/Masters/Items", Permission = PermissionNames.MastersView },
                new() { Title = "Units of Measure", Icon = "bi-circle", Url = "/Masters/Uoms", Permission = PermissionNames.MastersView },
                new() { Title = "Item Categories", Icon = "bi-circle", Url = "/Masters/Categories", Permission = PermissionNames.MastersView },
                new() { Title = "Suppliers", Icon = "bi-circle", Url = "/Masters/Suppliers", Permission = PermissionNames.SuppliersManage },
                new() { Title = "Customers", Icon = "bi-circle", Url = "/Masters/Customers", Permission = PermissionNames.CustomersManage },
                new() { Title = "Warehouses", Icon = "bi-circle", Url = "/Masters/Warehouses", Permission = PermissionNames.MastersManage },
                new() { Title = "Import master data", Icon = "bi-circle", Url = "/Masters/Import", Permission = PermissionNames.MastersManage }
            }
        },
        new MenuItem
        {
            Title = "Inventory",
            Icon = "bi-boxes",
            Children = new List<MenuItem>
            {
                new() { Title = "Stock on Hand", Icon = "bi-circle", Url = "/Inventory/StockOnHand", Permission = PermissionNames.InventoryView },
                new() { Title = "Stock Ledger", Icon = "bi-circle", Url = "/Inventory/StockLedger", Permission = PermissionNames.InventoryView },
                new() { Title = "Low Stock", Icon = "bi-circle", Url = "/Inventory/LowStock", Permission = PermissionNames.InventoryView },
                new() { Title = "Stock Adjustments", Icon = "bi-circle", Url = "/Inventory/Adjustments", Permission = PermissionNames.InventoryAdjust },
                new() { Title = "Stock Transfers", Icon = "bi-circle", Url = "/Inventory/Transfers", Permission = PermissionNames.InventoryTransfer },
                new() { Title = "Opening Stock", Icon = "bi-circle", Url = "/Inventory/OpeningStock", Permission = PermissionNames.InventoryAdjust }
            }
        },
        new MenuItem
        {
            Title = "Purchase",
            Icon = "bi-cart-plus",
            Children = new List<MenuItem>
            {
                new() { Title = "Purchase Orders", Icon = "bi-circle", Url = "/Purchase/Orders", Permission = PermissionNames.PurchaseView },
                new() { Title = "Goods Receipts", Icon = "bi-circle", Url = "/Purchase/Receipts", Permission = PermissionNames.PurchaseReceive },
                new() { Title = "Supplier Payments", Icon = "bi-circle", Url = "/Purchase/Payments", Permission = PermissionNames.PaymentsManage }
            }
        },
        new MenuItem
        {
            Title = "Sales",
            Icon = "bi-receipt",
            Children = new List<MenuItem>
            {
                new() { Title = "Sales Orders", Icon = "bi-circle", Url = "/Sales/Orders", Permission = PermissionNames.SalesView },
                new() { Title = "Deliveries", Icon = "bi-circle", Url = "/Sales/Deliveries", Permission = PermissionNames.SalesDeliver },
                new() { Title = "Invoices", Icon = "bi-circle", Url = "/Sales/Invoices", Permission = PermissionNames.SalesInvoice },
                new() { Title = "Customer Payments", Icon = "bi-circle", Url = "/Sales/Payments", Permission = PermissionNames.PaymentsManage }
            }
        },
        new MenuItem
        {
            Title = "Production",
            Icon = "bi-gear-wide-connected",
            Children = new List<MenuItem>
            {
                new() { Title = "Bill of Materials", Icon = "bi-circle", Url = "/Production/Bom", Permission = PermissionNames.ProductionView },
                new() { Title = "Production Orders", Icon = "bi-circle", Url = "/Production/Orders", Permission = PermissionNames.ProductionView }
            }
        },
        new MenuItem
        {
            Title = "Reports",
            Icon = "bi-bar-chart-line",
            Children = new List<MenuItem>
            {
                new() { Title = "All Reports", Icon = "bi-circle", Url = "/Reports", Permission = PermissionNames.ReportsView },
                new() { Title = "Cost & Profit", Icon = "bi-circle", Url = "/Reports/Profit", Permission = PermissionNames.ReportsViewCost }
            }
        },
        new MenuItem
        {
            Title = "Administration",
            Icon = "bi-shield-lock",
            Children = new List<MenuItem>
            {
                new() { Title = "Users", Icon = "bi-circle", Url = "/Admin/Users", Permission = PermissionNames.UsersManage },
                new() { Title = "Roles & Permissions", Icon = "bi-circle", Url = "/Admin/Roles", Permission = PermissionNames.RolesManage },
                new() { Title = "Login History", Icon = "bi-circle", Url = "/Admin/LoginHistory", Permission = PermissionNames.LoginHistoryView },
                new() { Title = "Audit Log", Icon = "bi-circle", Url = "/Admin/AuditLog", Permission = PermissionNames.AuditView },
                new() { Title = "Settings", Icon = "bi-circle", Url = "/Admin/Settings", Permission = PermissionNames.SettingsManage }
            }
        }
    };
}
