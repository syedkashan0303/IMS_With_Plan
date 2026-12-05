namespace IMS.Core.Enums;

/// <summary>
/// Reason for a stock ledger entry (plan §6.2). The sign of the quantity is carried by
/// <c>StockMovement.QtyBase</c> (stock in is positive, stock out is negative); the type only
/// explains where the movement came from.
/// </summary>
public enum MovementType
{
    OpeningStock = 1,
    PurchaseReceipt = 2,
    PurchaseReturn = 3,
    SaleIssue = 4,
    SaleReturn = 5,
    ProductionConsume = 6,
    ProductionReturn = 7,
    ProductionOutput = 8,
    AdjustmentIn = 9,
    AdjustmentOut = 10,
    TransferOut = 11,
    TransferIn = 12,
    Scrap = 13
}
