namespace IMS.Core.Constants;

/// <summary>
/// One entry of the permission catalog. <see cref="Name"/> is the value used in
/// <c>[HasPermission]</c> and stored as a role claim value.
/// </summary>
public sealed record PermissionDefinition(string Name, string DisplayName, string Module, int SortOrder);

/// <summary>
/// Central list of permissions (the source of truth for the database catalog and role seeding).
/// </summary>
public static class PermissionNames
{
    public const string DashboardView = "Dashboard.View";

    // Masters
    public const string MastersView = "Masters.View";
    public const string MastersManage = "Masters.Manage";
    public const string SuppliersManage = "Masters.Suppliers.Manage";
    public const string CustomersManage = "Masters.Customers.Manage";

    // Inventory
    public const string InventoryView = "Inventory.View";
    public const string InventoryAdjust = "Inventory.Adjust";
    public const string InventoryAdjustApprove = "Inventory.AdjustApprove";
    public const string InventoryTransfer = "Inventory.Transfer";

    // Purchase
    public const string PurchaseView = "Purchase.View";
    public const string PurchaseCreate = "Purchase.Create";
    public const string PurchaseApprove = "Purchase.Approve";
    public const string PurchaseReceive = "Purchase.Receive";
    public const string PurchaseCancel = "Purchase.Cancel";

    // Sales
    public const string SalesView = "Sales.View";
    public const string SalesCreate = "Sales.Create";
    public const string SalesConfirm = "Sales.Confirm";
    public const string SalesDeliver = "Sales.Deliver";
    public const string SalesInvoice = "Sales.Invoice";
    public const string SalesCancel = "Sales.Cancel";

    // Production
    public const string ProductionView = "Production.View";
    public const string ProductionManage = "Production.Manage";
    public const string ProductionIssue = "Production.Issue";
    public const string ProductionComplete = "Production.Complete";

    // Payments
    public const string PaymentsManage = "Payments.Manage";

    // Reports
    public const string ReportsView = "Reports.View";
    public const string ReportsViewCost = "Reports.ViewCost";

    // Administration
    public const string UsersManage = "Users.Manage";
    public const string RolesManage = "Roles.Manage";
    public const string LoginHistoryView = "LoginHistory.View";
    public const string AuditView = "Audit.View";
    public const string SettingsManage = "Settings.Manage";

    /// <summary>All permissions with their UI metadata, ordered by module then sort order.</summary>
    public static IReadOnlyList<PermissionDefinition> All { get; } = new PermissionDefinition[]
    {
        new(DashboardView, "View dashboard", "Dashboard", 10),

        new(MastersView, "View master data", "Masters", 10),
        new(MastersManage, "Manage items, UoM, categories and warehouses", "Masters", 20),
        new(SuppliersManage, "Manage suppliers", "Masters", 30),
        new(CustomersManage, "Manage customers", "Masters", 40),

        new(InventoryView, "View stock and stock ledger", "Inventory", 10),
        new(InventoryAdjust, "Post stock adjustments and opening stock", "Inventory", 20),
        new(InventoryTransfer, "Post stock transfers between warehouses", "Inventory", 30),
        new(InventoryAdjustApprove, "Post adjustments above the approval threshold", "Inventory", 40),

        new(PurchaseView, "View purchase orders and goods receipts", "Purchase", 10),
        new(PurchaseCreate, "Create and edit purchase orders", "Purchase", 20),
        new(PurchaseApprove, "Approve purchase orders", "Purchase", 30),
        new(PurchaseReceive, "Post goods receipts (stock in)", "Purchase", 40),
        new(PurchaseCancel, "Cancel purchase documents", "Purchase", 50),

        new(SalesView, "View sales orders, deliveries and invoices", "Sales", 10),
        new(SalesCreate, "Create and edit sales orders", "Sales", 20),
        new(SalesConfirm, "Confirm sales orders", "Sales", 30),
        new(SalesDeliver, "Post deliveries (stock out)", "Sales", 40),
        new(SalesInvoice, "Create invoices", "Sales", 50),
        new(SalesCancel, "Cancel sales documents", "Sales", 60),

        new(ProductionView, "View BOMs and production orders", "Production", 10),
        new(ProductionManage, "Create and release production orders", "Production", 20),
        new(ProductionIssue, "Issue material to production", "Production", 30),
        new(ProductionComplete, "Complete production orders", "Production", 40),

        new(PaymentsManage, "Record supplier and customer payments", "Payments", 10),

        new(ReportsView, "View reports", "Reports", 10),
        new(ReportsViewCost, "View cost, margin and profit figures", "Reports", 20),

        new(UsersManage, "Manage users", "Administration", 10),
        new(RolesManage, "Manage roles and permissions", "Administration", 20),
        new(LoginHistoryView, "View login history", "Administration", 30),
        new(AuditView, "View the audit log", "Administration", 40),
        new(SettingsManage, "Manage application settings", "Administration", 50)
    };

    /// <summary>Permission names only.</summary>
    public static IReadOnlyList<string> AllNames { get; } = All.Select(p => p.Name).ToArray();

    /// <summary>Module names in catalog order (used for the permission tree).</summary>
    public static IReadOnlyList<string> Modules { get; } = All.Select(p => p.Module).Distinct().ToArray();
}
