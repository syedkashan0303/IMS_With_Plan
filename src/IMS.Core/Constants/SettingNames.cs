namespace IMS.Core.Constants;

/// <summary>Well known setting keys (stored in the Settings table).</summary>
public static class SettingNames
{
    public const string AllowNegativeStock = "Inventory.AllowNegativeStock";
    public const string OverReceiptTolerancePercent = "Purchase.OverReceiptTolerancePercent";
    public const string PurchaseRequireSeparateApprover = "Purchase.RequireSeparateApprover";
    public const string PurchaseDefaultTaxPercent = "Purchase.DefaultTaxPercent";
    public const string DefaultTaxPercent = "Sales.DefaultTaxPercent";
    public const string AdjustmentApprovalThreshold = "Inventory.AdjustmentApprovalThreshold";
    public const string CompanyName = "Company.Name";
    public const string CompanyAddress = "Company.Address";
    public const string CompanyPhone = "Company.Phone";
    public const string LowStockEmail = "Inventory.LowStockEmail";
}
