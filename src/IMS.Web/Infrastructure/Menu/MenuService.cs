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
        var normalizedPath = path.Length > 1 ? path.TrimEnd('/') : path;

        foreach (var item in items)
        {
            foreach (var child in item.Children)
            {
                child.IsActive = IsItemActive(child, normalizedPath);
            }

            item.IsActive = item.Children.Count == 0 && IsItemActive(item, normalizedPath);
        }
    }

    private static bool IsItemActive(MenuItem item, string path)
    {
        if (MatchesPath(item.Url, path, item.ExactMatchOnly))
        {
            return true;
        }

        foreach (var prefix in item.ActivePrefixes)
        {
            if (MatchesPath(prefix, path, exactOnly: false))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesPath(string? candidate, string path, bool exactOnly)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        if (string.Equals(path, "/", StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(candidate, "/Dashboard", StringComparison.OrdinalIgnoreCase);
        }

        if (path.Equals(candidate, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !exactOnly && path.StartsWith(candidate + "/", StringComparison.OrdinalIgnoreCase);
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
                new() { Title = "Items", Icon = "bi-tag", Url = "/Masters/Items", ActivePrefixes = new[] { "/Masters/ItemCreate", "/Masters/ItemEdit" }, Permission = PermissionNames.MastersView },
                new() { Title = "Raw Materials", Icon = "bi-layers", Url = "/Masters/RawMaterials", Permission = PermissionNames.MastersView },
                new() { Title = "Units of Measure", Icon = "bi-rulers", Url = "/Masters/Uoms", ActivePrefixes = new[] { "/Masters/UomCreate", "/Masters/UomEdit" }, Permission = PermissionNames.MastersView },
                new() { Title = "Item Categories", Icon = "bi-diagram-3", Url = "/Masters/Categories", ActivePrefixes = new[] { "/Masters/CategoryCreate", "/Masters/CategoryEdit" }, Permission = PermissionNames.MastersView },
                new() { Title = "Suppliers", Icon = "bi-truck", Url = "/Masters/Suppliers", ActivePrefixes = new[] { "/Masters/SupplierCreate", "/Masters/SupplierEdit" }, Permission = PermissionNames.SuppliersManage },
                new() { Title = "Customers", Icon = "bi-people", Url = "/Masters/Customers", ActivePrefixes = new[] { "/Masters/CustomerCreate", "/Masters/CustomerEdit" }, Permission = PermissionNames.CustomersManage },
                new() { Title = "Warehouses", Icon = "bi-building", Url = "/Masters/Warehouses", ActivePrefixes = new[] { "/Masters/WarehouseCreate", "/Masters/WarehouseEdit" }, Permission = PermissionNames.MastersManage },
                new() { Title = "Import master data", Icon = "bi-file-earmark-arrow-up", Url = "/Masters/Import", Permission = PermissionNames.MastersManage }
            }
        },
        new MenuItem
        {
            Title = "Inventory",
            Icon = "bi-boxes",
            Children = new List<MenuItem>
            {
                new() { Title = "Stock on Hand", Icon = "bi-clipboard-check", Url = "/Inventory/StockOnHand", ActivePrefixes = new[] { "/Inventory/OpeningStock" }, Permission = PermissionNames.InventoryView },
                new() { Title = "Stock Ledger", Icon = "bi-journal-text", Url = "/Inventory/StockLedger", Permission = PermissionNames.InventoryView },
                new() { Title = "Stock Transfers", Icon = "bi-arrow-left-right", Url = "/Inventory/Transfers", ActivePrefixes = new[] { "/Inventory/TransferCreate", "/Inventory/TransferDetails" }, Permission = PermissionNames.InventoryTransfer },
                new() { Title = "Stock Adjustments", Icon = "bi-sliders", Url = "/Inventory/Adjustments", ActivePrefixes = new[] { "/Inventory/AdjustmentCreate", "/Inventory/AdjustmentDetails" }, Permission = PermissionNames.InventoryAdjust },
                new() { Title = "Low Stock", Icon = "bi-exclamation-triangle", Url = "/Inventory/LowStock", Permission = PermissionNames.InventoryView }
            }
        },
        new MenuItem
        {
            Title = "Purchase",
            Icon = "bi-cart-plus",
            Children = new List<MenuItem>
            {
                new() { Title = "Purchase Orders", Icon = "bi-bag-plus", Url = "/Purchase/Orders", ActivePrefixes = new[] { "/Purchase/OrderCreate", "/Purchase/OrderEdit", "/Purchase/OrderDetails", "/Purchase/OrderPrint" }, Permission = PermissionNames.PurchaseView },
                new() { Title = "Goods Receipts", Icon = "bi-box-arrow-in-down", Url = "/Purchase/Receipts", ActivePrefixes = new[] { "/Purchase/ReceiptCreate", "/Purchase/ReceiptDetails", "/Purchase/OrderReceive" }, Permission = PermissionNames.PurchaseReceive },
                new() { Title = "Supplier Payments", Icon = "bi-cash-stack", Url = "/Purchase/Payments", ActivePrefixes = new[] { "/Purchase/PaymentCreate", "/Purchase/PaymentDetails", "/Purchase/PaymentAddInstallment" }, Permission = PermissionNames.PaymentsManage },
                new() { Title = "Supplier Ledger", Icon = "bi-journal-bookmark", Url = "/Purchase/SupplierLedger", Permission = PermissionNames.PaymentsManage }
            }
        },
        new MenuItem
        {
            Title = "Sales",
            Icon = "bi-receipt",
            Children = new List<MenuItem>
            {
                new() { Title = "Sales Orders", Icon = "bi-cart-check", Url = "/Sales/Orders", ActivePrefixes = new[] { "/Sales/OrderCreate", "/Sales/OrderEdit", "/Sales/OrderDetails", "/Sales/OrderPrint" }, Permission = PermissionNames.SalesView },
                new() { Title = "Deliveries", Icon = "bi-box-arrow-up-right", Url = "/Sales/Deliveries", ActivePrefixes = new[] { "/Sales/DeliveryCreate", "/Sales/DeliveryDetails", "/Sales/OrderDeliver" }, Permission = PermissionNames.SalesView },
                new() { Title = "Invoices", Icon = "bi-receipt-cutoff", Url = "/Sales/Invoices", ActivePrefixes = new[] { "/Sales/InvoiceCreate", "/Sales/InvoiceFromDelivery", "/Sales/InvoiceDetails", "/Sales/InvoiceAddPayment" }, Permission = PermissionNames.SalesView },
                new() { Title = "Customer Payments", Icon = "bi-cash-coin", Url = "/Sales/Payments", ActivePrefixes = new[] { "/Sales/PaymentCreate", "/Sales/PaymentDetails", "/Sales/CustomerLedger" }, Permission = PermissionNames.PaymentsManage }
            }
        },
        new MenuItem
        {
            Title = "Production",
            Icon = "bi-gear-wide-connected",
            Children = new List<MenuItem>
            {
                new() { Title = "Bill of Materials", Icon = "bi-list-check", Url = "/Production/Bom", ActivePrefixes = new[] { "/Production/BomCreate", "/Production/BomEdit", "/Production/BomDetails" }, Permission = PermissionNames.ProductionView },
                new() { Title = "BOM Explosion", Icon = "bi-diagram-2", Url = "/Production/BomExplosion", Permission = PermissionNames.ProductionView },
                new() { Title = "Production Orders", Icon = "bi-tools", Url = "/Production/Orders", ActivePrefixes = new[] { "/Production/OrderCreate", "/Production/OrderDetails", "/Production/OrderIssue", "/Production/OrderReturn", "/Production/OrderComplete" }, Permission = PermissionNames.ProductionView }
            }
        },
        new MenuItem
        {
            Title = "Reports",
            Icon = "bi-bar-chart-line",
            Children = new List<MenuItem>
            {
                new() { Title = "All Reports", Icon = "bi-file-earmark-bar-graph", Url = "/Reports", ExactMatchOnly = true, Permission = PermissionNames.ReportsView },
                new() { Title = "Cost & Profit", Icon = "bi-graph-up-arrow", Url = "/Reports/Profit", Permission = PermissionNames.ReportsViewCost }
            }
        },
        new MenuItem
        {
            Title = "Administration",
            Icon = "bi-shield-lock",
            Children = new List<MenuItem>
            {
                new() { Title = "Users", Icon = "bi-person-gear", Url = "/Admin/Users", Permission = PermissionNames.UsersManage },
                new() { Title = "Roles & Permissions", Icon = "bi-key", Url = "/Admin/Roles", Permission = PermissionNames.RolesManage },
                new() { Title = "Login History", Icon = "bi-clock-history", Url = "/Admin/LoginHistory", Permission = PermissionNames.LoginHistoryView },
                new() { Title = "Audit Log", Icon = "bi-shield-check", Url = "/Admin/AuditLog", Permission = PermissionNames.AuditView },
                new() { Title = "Settings", Icon = "bi-gear", Url = "/Admin/Settings", Permission = PermissionNames.SettingsManage }
            }
        }
    };
}
