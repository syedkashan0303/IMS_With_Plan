namespace IMS.Core.Enums;

/// <summary>Human readable names used on screens and in toasts.</summary>
public static class EnumDisplayNames
{
    public static string DisplayName(this StockAdjustmentReason reason) => reason switch
    {
        StockAdjustmentReason.Damaged => "Damaged",
        StockAdjustmentReason.CountError => "Count error",
        StockAdjustmentReason.Theft => "Theft",
        StockAdjustmentReason.Other => "Other",
        StockAdjustmentReason.Opening => "Opening / Balance forward",
        _ => reason.ToString()
    };

    public static string DisplayName(this StockDocumentStatus status) => status switch
    {
        StockDocumentStatus.Draft => "Draft",
        StockDocumentStatus.Posted => "Posted",
        StockDocumentStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string DisplayName(this PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Draft => "Draft",
        PurchaseOrderStatus.Approved => "Approved",
        PurchaseOrderStatus.PartiallyReceived => "Partially received",
        PurchaseOrderStatus.Received => "Received",
        PurchaseOrderStatus.Closed => "Closed",
        PurchaseOrderStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string DisplayName(this SalesOrderStatus status) => status switch
    {
        SalesOrderStatus.Draft => "Draft",
        SalesOrderStatus.Confirmed => "Confirmed",
        SalesOrderStatus.PartiallyDelivered => "Partially delivered",
        SalesOrderStatus.Delivered => "Delivered",
        SalesOrderStatus.Invoiced => "Invoiced",
        SalesOrderStatus.Paid => "Paid",
        SalesOrderStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string DisplayName(this InvoiceStatus status) => status switch
    {
        InvoiceStatus.Unpaid => "Unpaid",
        InvoiceStatus.Partial => "Partially paid",
        InvoiceStatus.Paid => "Paid",
        InvoiceStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string DisplayName(this GoodsReceiptStatus status) => status switch
    {
        GoodsReceiptStatus.Draft => "Draft",
        GoodsReceiptStatus.Posted => "Posted",
        GoodsReceiptStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string DisplayName(this ProductionOrderStatus status) => status switch
    {
        ProductionOrderStatus.Planned => "Planned",
        ProductionOrderStatus.Released => "Released",
        ProductionOrderStatus.InProgress => "In progress",
        ProductionOrderStatus.Completed => "Completed",
        ProductionOrderStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string DisplayName(this TradeScope scope) => scope switch
    {
        TradeScope.National => "National (Local)",
        TradeScope.International => "International",
        _ => scope.ToString()
    };

    public static string DisplayName(this PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Cash",
        PaymentMethod.BankTransfer => "Bank transfer",
        PaymentMethod.Cheque => "Cheque",
        PaymentMethod.Online => "Online",
        _ => method.ToString()
    };

    public static string DisplayName(this SupplierPaymentStatus status) => status switch
    {
        SupplierPaymentStatus.Pending => "Pending",
        SupplierPaymentStatus.PartiallyPaid => "Partially paid",
        SupplierPaymentStatus.Paid => "Paid",
        SupplierPaymentStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };
}
