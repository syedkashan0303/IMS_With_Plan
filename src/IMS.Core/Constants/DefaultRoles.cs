namespace IMS.Core.Constants;

/// <summary>Default permission set of a seeded role.</summary>
public sealed record RoleDefinition(string Name, string Description, IReadOnlyList<string> Permissions);

/// <summary>
/// Seeded roles and their permission matrix (Claude_Plan.md, section 8.1).
/// </summary>
public static class DefaultRoles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string PurchaseOfficer = "Purchase Officer";
    public const string SalesOfficer = "Sales Officer";
    public const string StoreKeeper = "Store Keeper";
    public const string ProductionSupervisor = "Production Supervisor";
    public const string Accountant = "Accountant";
    public const string Viewer = "Viewer";

    /// <summary>Permissions every operational role needs to reach the application shell.</summary>
    private static readonly string[] BaseView =
    {
        PermissionNames.DashboardView,
        PermissionNames.MastersView
    };

    public static IReadOnlyList<RoleDefinition> All { get; } = new RoleDefinition[]
    {
        new(Admin, "Full access to every module and administration screen.", PermissionNames.AllNames),

        new(Manager,
            "Approves documents, views every module and can see cost/profit figures.",
            new[]
            {
                PermissionNames.DashboardView,
                PermissionNames.MastersView,
                PermissionNames.InventoryView,
                PermissionNames.InventoryAdjustApprove,
                PermissionNames.PurchaseView,
                PermissionNames.PurchaseApprove,
                PermissionNames.SalesView,
                PermissionNames.SalesConfirm,
                PermissionNames.ProductionView,
                PermissionNames.ReportsView,
                PermissionNames.ReportsViewCost
            }),

        new(PurchaseOfficer,
            "Prepares and receives purchase documents (cannot approve).",
            BaseView.Concat(new[]
            {
                PermissionNames.SuppliersManage,
                PermissionNames.InventoryView,
                PermissionNames.PurchaseView,
                PermissionNames.PurchaseCreate,
                PermissionNames.PurchaseReceive,
                PermissionNames.PurchaseCancel,
                PermissionNames.ReportsView
            }).ToArray()),

        new(SalesOfficer,
            "Prepares sales orders, deliveries and invoices (cannot cancel).",
            BaseView.Concat(new[]
            {
                PermissionNames.CustomersManage,
                PermissionNames.InventoryView,
                PermissionNames.SalesView,
                PermissionNames.SalesCreate,
                PermissionNames.SalesConfirm,
                PermissionNames.SalesDeliver,
                PermissionNames.SalesInvoice,
                PermissionNames.ReportsView
            }).ToArray()),

        new(StoreKeeper,
            "Receives goods, delivers goods and maintains stock.",
            BaseView.Concat(new[]
            {
                PermissionNames.InventoryView,
                PermissionNames.InventoryAdjust,
                PermissionNames.InventoryTransfer,
                PermissionNames.PurchaseReceive,
                PermissionNames.SalesDeliver
            }).ToArray()),

        new(ProductionSupervisor,
            "Plans, issues and completes production orders.",
            BaseView.Concat(new[]
            {
                PermissionNames.InventoryView,
                PermissionNames.ProductionView,
                PermissionNames.ProductionManage,
                PermissionNames.ProductionIssue,
                PermissionNames.ProductionComplete
            }).ToArray()),

        new(Accountant,
            "Records payments and views financial reports including cost and profit.",
            new[]
            {
                PermissionNames.DashboardView,
                PermissionNames.InventoryView,
                PermissionNames.PurchaseView,
                PermissionNames.SalesView,
                PermissionNames.PaymentsManage,
                PermissionNames.ReportsView,
                PermissionNames.ReportsViewCost
            }),

        new(Viewer,
            "Read-only access to the dashboard and reports.",
            new[]
            {
                PermissionNames.DashboardView,
                PermissionNames.ReportsView
            })
    };

    public static IReadOnlyList<string> AllNames { get; } = All.Select(r => r.Name).ToArray();

    /// <summary>Finds a seeded role definition by name (case insensitive).</summary>
    public static RoleDefinition? Find(string name) =>
        All.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
}
