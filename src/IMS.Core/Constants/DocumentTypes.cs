namespace IMS.Core.Constants;

/// <summary>Document type codes used by <c>DocumentSequences</c> (plan §8.7).</summary>
public static class DocumentTypes
{
    public const string PurchaseOrder = "PO";
    public const string GoodsReceipt = "GRN";
    public const string SalesOrder = "SO";
    public const string Delivery = "DEL";
    public const string Invoice = "INV";
    public const string Bom = "BOM";
    public const string Production = "PRD";
    public const string Adjustment = "ADJ";
    public const string Transfer = "TRF";
    public const string Payment = "PAY";
}
