using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Purchase;

/// <summary>
/// One extra expense line on a <see cref="GoodsReceipt"/> (freight, customs duty, clearing,
/// port charges, etc.). All expense lines are allocated into the landed unit cost in PKR.
/// </summary>
public class GoodsReceiptExpense : BaseEntity
{
    public int GrnId { get; set; }

    public GoodsReceipt? Grn { get; set; }

    public int ExpenseTypeId { get; set; }

    public ExpenseType? ExpenseType { get; set; }

    public string? PartyName { get; set; }

    public string? BillNo { get; set; }

    public decimal Amount { get; set; }

    /// <summary>When true, this expense is added to the supplier's PO payment payable.</summary>
    public bool AddToSupplierPayment { get; set; }

    public string? Remarks { get; set; }
}
