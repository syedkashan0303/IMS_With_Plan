namespace IMS.Web.ViewModels;

public sealed class DashboardIndexViewModel
{
    public bool CanViewCost { get; init; }

    public bool CanViewSales { get; init; }

    public bool CanViewPurchase { get; init; }

    public bool CanViewInventory { get; init; }

    public bool CanViewProduction { get; init; }

    public bool CanManagePayments { get; init; }

    public bool CanCreatePurchaseOrder { get; init; }
}
